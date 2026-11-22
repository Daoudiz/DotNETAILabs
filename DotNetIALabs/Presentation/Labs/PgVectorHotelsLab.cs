using DotNetIALabs.Configuration;
using DotNetIALabs.Data;
using DotNetIALabs.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.VectorData;

namespace DotNetIALabs.Presentation.Labs;

public sealed class PgVectorHotelsLab
{
    private const string CollectionName = "ollama_hotels_v1";
    private const int DefaultResultCount = 3;

    private readonly VectorStore _vectorStore;
    private readonly IEmbeddingGenerator<string, Embedding<float>>
        _embeddingGenerator;
    private readonly AiOptions _aiOptions;
    private readonly int _embeddingDimensions;

    public PgVectorHotelsLab(
        VectorStore vectorStore,
        IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
        IOptions<AiOptions> aiOptions)
    {
        _vectorStore = vectorStore;
        _embeddingGenerator = embeddingGenerator;
        _aiOptions = aiOptions.Value;
        _embeddingDimensions = Helpers.GetActiveEmbeddingDimensions(
            _aiOptions);
    }

    public async Task InitializeAsync(
        CancellationToken cancellationToken)
    {
        ValidateConfiguration();

        VectorStoreCollection<long, HotelRecord> collection =
            GetCollection();

        await collection.EnsureCollectionExistsAsync(
            cancellationToken: cancellationToken);

        foreach (HotelSeed seed in HotelsCatalog.All)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ReadOnlyMemory<float> embedding = await GenerateVectorAsync(
                seed.Description,
                cancellationToken);

            HotelRecord hotel = new()
            {
                HotelId = seed.HotelId,
                HotelName = seed.HotelName,
                Description = seed.Description,
                City = seed.City,
                Category = seed.Category,
                DescriptionEmbedding = embedding
            };

            await collection.UpsertAsync(
                hotel,
                cancellationToken: cancellationToken);

            Console.WriteLine(
                $"Hôtel {hotel.HotelId} enregistré : {hotel.HotelName}.");
        }

        Console.WriteLine(
            $"Collection '{CollectionName}' initialisée avec " +
            $"{HotelsCatalog.All.Count} hôtels.");
    }

    public async Task RunSearchAsync(
        CancellationToken cancellationToken)
    {
        ValidateConfiguration();

        VectorStoreCollection<long, HotelRecord> collection =
            GetCollection();

        await EnsureCollectionExistsAsync(collection, cancellationToken);

        Console.WriteLine(
            "Décrivez l'hôtel recherché, ou saisissez 'exit'.");

        while (!cancellationToken.IsCancellationRequested)
        {
            Console.Write("Recherche : ");
            string? input = await Console.In.ReadLineAsync(cancellationToken);

            if (input is null ||
                input.Equals("exit", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string query = input.Trim();

            if (query.Length == 0)
            {
                continue;
            }

            await DisplaySearchResultsAsync(
                collection,
                query,
                options: new VectorSearchOptions<HotelRecord>
                {
                    IncludeVectors = false
                },
                cancellationToken);
        }
    }

    public async Task DisplayHotelAsync(
        long hotelId,
        CancellationToken cancellationToken)
    {
        VectorStoreCollection<long, HotelRecord> collection =
            GetCollection();

        await EnsureCollectionExistsAsync(collection, cancellationToken);

        HotelRecord? hotel = await collection.GetAsync(
            hotelId,
            cancellationToken: cancellationToken);

        if (hotel is null)
        {
            Console.WriteLine($"Hôtel {hotelId} introuvable.");
            return;
        }

        DisplayHotel(hotel);
    }

    public async Task DisplayHotelsAsync(
        IEnumerable<long> hotelIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hotelIds);

        VectorStoreCollection<long, HotelRecord> collection =
            GetCollection();

        await EnsureCollectionExistsAsync(collection, cancellationToken);

        await foreach (HotelRecord hotel in collection.GetAsync(
            hotelIds,
            cancellationToken: cancellationToken))
        {
            DisplayHotel(hotel);
        }
    }

    public async Task SearchByCityAsync(
        string city,
        string query,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(city);
        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        ValidateConfiguration();

        VectorStoreCollection<long, HotelRecord> collection =
            GetCollection();

        await EnsureCollectionExistsAsync(collection, cancellationToken);

        VectorSearchOptions<HotelRecord> options = new()
        {
            Filter = hotel => hotel.City == city,
            IncludeVectors = false
        };

        await DisplaySearchResultsAsync(
            collection,
            query,
            options,
            cancellationToken);
    }

    public async Task RunPagedSearchAsync(
        string query,
        int skip,
        int top,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(top);

        ValidateConfiguration();

        VectorStoreCollection<long, HotelRecord> collection =
            GetCollection();

        await EnsureCollectionExistsAsync(collection, cancellationToken);

        await DisplaySearchResultsAsync(
            collection,
            query,
            new VectorSearchOptions<HotelRecord>
            {
                Skip = skip,
                IncludeVectors = false
            },
            cancellationToken,
            top);
    }

    public async Task DeleteHotelAsync(
        long hotelId,
        CancellationToken cancellationToken)
    {
        VectorStoreCollection<long, HotelRecord> collection =
            GetCollection();

        await EnsureCollectionExistsAsync(collection, cancellationToken);
        await collection.DeleteAsync(hotelId, cancellationToken);

        Console.WriteLine($"Hôtel {hotelId} supprimé.");
    }

    public async Task DeleteCollectionAsync(
        CancellationToken cancellationToken)
    {
        VectorStoreCollection<long, HotelRecord> collection =
            GetCollection();

        await collection.EnsureCollectionDeletedAsync(cancellationToken);

        Console.WriteLine($"Collection '{CollectionName}' supprimée.");
    }

    private async Task DisplaySearchResultsAsync(
        VectorStoreCollection<long, HotelRecord> collection,
        string query,
        VectorSearchOptions<HotelRecord> options,
        CancellationToken cancellationToken,
        int top = DefaultResultCount)
    {
        ReadOnlyMemory<float> queryEmbedding = await GenerateVectorAsync(
            query,
            cancellationToken);

        bool hasResult = false;

        await foreach (VectorSearchResult<HotelRecord> result in
            collection.SearchAsync(
                queryEmbedding,
                top: top,
                options: options,
                cancellationToken: cancellationToken))
        {
            hasResult = true;

            Console.WriteLine(
                $"- Distance : {result.Score:F4}\n" +
                $"  Hôtel    : {result.Record.HotelName}\n" +
                $"  Ville    : {result.Record.City}\n" +
                $"  Catégorie: {result.Record.Category}\n" +
                $"  Détail   : {result.Record.Description}");
        }

        if (!hasResult)
        {
            Console.WriteLine("Aucun hôtel trouvé.");
        }
    }

    private void ValidateConfiguration()
    {
        if (!_aiOptions.Provider.Equals(
                AiOptions.OllamaProvider,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Ce lab nécessite AI:Provider = Ollama.");
        }

        if (_embeddingDimensions != HotelRecord.VectorDimensions)
        {
            throw new InvalidOperationException(
                $"HotelRecord attend {HotelRecord.VectorDimensions} " +
                $"dimensions, mais la configuration en déclare " +
                $"{_embeddingDimensions}. Créez une nouvelle version du " +
                "modèle et de la collection avant de changer de dimension.");
        }
    }

    private VectorStoreCollection<long, HotelRecord> GetCollection() =>
        _vectorStore.GetCollection<long, HotelRecord>(CollectionName);

    private async Task<ReadOnlyMemory<float>> GenerateVectorAsync(
        string text,
        CancellationToken cancellationToken)
    {
        GeneratedEmbeddings<Embedding<float>> embeddings =
            await _embeddingGenerator.GenerateAsync(
                [text],
                cancellationToken: cancellationToken);

        if (embeddings.Count != 1)
        {
            throw new InvalidOperationException(
                $"Le fournisseur a retourné {embeddings.Count} embeddings " +
                "au lieu de 1.");
        }

        ReadOnlyMemory<float> vector = embeddings[0].Vector;

        if (vector.Length != _embeddingDimensions)
        {
            throw new InvalidOperationException(
                $"Le modèle a produit {vector.Length} dimensions, " +
                $"mais la configuration en déclare " +
                $"{_embeddingDimensions}.");
        }

        return vector;
    }

    private static async Task EnsureCollectionExistsAsync(
        VectorStoreCollection<long, HotelRecord> collection,
        CancellationToken cancellationToken)
    {
        if (!await collection.CollectionExistsAsync(cancellationToken))
        {
            throw new InvalidOperationException(
                $"La collection '{CollectionName}' n'existe pas. " +
                "Exécutez d'abord son initialisation.");
        }
    }

    private static void DisplayHotel(HotelRecord hotel)
    {
        Console.WriteLine(
            $"{hotel.HotelId} - {hotel.HotelName}\n" +
            $"Ville      : {hotel.City}\n" +
            $"Catégorie  : {hotel.Category}\n" +
            $"Description: {hotel.Description}");
    }
}
