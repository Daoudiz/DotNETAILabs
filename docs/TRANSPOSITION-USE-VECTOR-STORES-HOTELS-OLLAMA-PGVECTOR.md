# Transposition du lab « Use vector stores » avec Hotels, Ollama et pgvector

## 1. Objet du document

Ce document décrit la transposition fidèle du lab Microsoft Learn
[Use vector stores in .NET AI apps](https://learn.microsoft.com/en-ca/dotnet/ai/vector-stores/how-to/use-vector-stores)
dans le projet `DotNetIALabs`.

Le modèle pédagogique reste celui des hôtels. Les adaptations portent uniquement
sur les composants techniques :

| Lab Microsoft | Transposition locale |
|---|---|
| modèle `Hotel` | modèle `HotelRecord` |
| `InMemoryVectorStore` | PostgreSQL avec pgvector |
| embeddings artificiels de 4 dimensions | embeddings Ollama réels de 768 dimensions |
| données perdues à l'arrêt | données persistées dans PostgreSQL |
| opérations enchaînées | initialisation et recherche séparées |

Le lab doit couvrir les opérations présentées dans la formation :

- définition d'un modèle vectoriel ;
- création d'un magasin et d'une collection ;
- création physique de la collection ;
- insertion et mise à jour avec `UpsertAsync` ;
- récupération par clé avec `GetAsync` ;
- recherche vectorielle avec `SearchAsync` ;
- filtrage et options de recherche ;
- suppression d'un record ;
- suppression de la collection ;
- réouverture de la collection depuis une autre exécution.

Ce lab ne constitue pas encore un RAG. Il ne lit pas de PDF ou de Markdown et ne
génère pas de réponse avec un modèle de chat.

## 2. Flux fonctionnel

### Initialisation

```text
HotelSeed
    -> description de l'hôtel
    -> IEmbeddingGenerator Ollama
    -> vecteur de 768 dimensions
    -> HotelRecord
    -> UpsertAsync
    -> table pgvector
```

### Recherche

```text
question de l'utilisateur
    -> IEmbeddingGenerator Ollama
    -> vecteur de 768 dimensions
    -> SearchAsync dans PostgreSQL
    -> hôtels classés par distance cosinus
```

L'initialisation et la recherche ne partagent aucun objet en mémoire. PostgreSQL
constitue le seul état partagé.

## 3. Structure cible

```text
DotNetIALabs/
|-- Data/
|   `-- HotelsCatalog.cs                     # nouveau
|-- Models/
|   `-- HotelRecord.cs                       # nouveau
|-- Infrastructure/
|   `-- DependencyInjection.cs               # enregistrement du lab
|-- Presentation/
|   |-- ConsoleChatRunner.cs                  # commandes du menu
|   `-- Labs/
|       `-- OllamaPgVectorHotelsLab.cs        # nouveau
`-- appsettings.json                          # configuration existante
```

Cette étape reste volontairement simple. Il n'est pas nécessaire de créer
`IHotelService`, `IHotelRepository` ou une architecture en couches supplémentaire.

## 4. Prérequis

### 4.1 Ollama

Vérifier l'installation et les modèles disponibles :

```powershell
ollama --version
ollama list
```

Télécharger le modèle d'embedding si nécessaire :

```powershell
ollama pull nomic-embed-text-v2-moe
```

La configuration actuelle attend :

```json
{
  "AI": {
    "Provider": "Ollama",
    "Providers": {
      "Ollama": {
        "EmbeddingModel": "nomic-embed-text-v2-moe",
        "EmbeddingDimensions": 768,
        "Endpoint": "http://localhost:11434"
      }
    }
  }
}
```

Le modèle de chat configuré dans `AI:Providers:Ollama:Model` n'est pas utilisé
dans ce lab.

### 4.2 PostgreSQL et pgvector

PostgreSQL doit fonctionner et la base ciblée par
`ConnectionStrings:VectorStore` doit contenir l'extension pgvector :

```sql
CREATE EXTENSION IF NOT EXISTS vector;
```

Vérification :

```sql
SELECT extname, extversion
FROM pg_extension
WHERE extname = 'vector';
```

### 4.3 Packages

Les packages nécessaires sont déjà présents dans le projet :

```xml
<PackageReference Include="Microsoft.Extensions.AI" Version="10.11.0" />
<PackageReference Include="OllamaSharp" Version="5.4.30" />
<PackageReference Include="CommunityToolkit.VectorData.PgVector" Version="1.0.1" />
```

Aucun package supplémentaire n'est nécessaire.

Ne pas supprimer `CommunityToolkit.VectorData.InMemory` tant que les autres labs
du projet utilisent encore `InMemoryVectorStore`.

Vérifier la cohérence des dépendances vectorielles :

```powershell
dotnet list .\DotNetIALabs\DotNetIALabs.csproj package --include-transitive
```

Une mise à jour isolée de `Microsoft.Extensions.VectorData` peut produire une
erreur binaire du type `Method not found` si le provider pgvector attend une
autre version.

## 5. Modèle `HotelRecord`

Créer `Models/HotelRecord.cs` :

```csharp
using Microsoft.Extensions.VectorData;

namespace DotNetIALabs.Models;

public sealed class HotelRecord
{
    public const int VectorDimensions = 768;

    [VectorStoreKey]
    public long HotelId { get; init; }

    [VectorStoreData(IsIndexed = true)]
    public required string HotelName { get; init; }

    [VectorStoreData]
    public required string Description { get; init; }

    [VectorStoreData(IsIndexed = true)]
    public required string City { get; init; }

    [VectorStoreData(IsIndexed = true)]
    public required string Category { get; init; }

    [VectorStoreVector(
        Dimensions: VectorDimensions,
        DistanceFunction = DistanceFunction.CosineDistance,
        IndexKind = IndexKind.Hnsw)]
    public ReadOnlyMemory<float>? DescriptionEmbedding { get; set; }
}
```

### 5.1 `VectorStoreKey`

```csharp
[VectorStoreKey]
public long HotelId { get; init; }
```

Cette propriété identifie un hôtel de manière unique. Elle correspond
conceptuellement à une clé primaire relationnelle.

Le tutoriel en mémoire utilise `ulong`. La transposition utilise `long`, car
PostgreSQL possède un type `bigint` signé mais pas de type entier 64 bits non
signé natif. Ce changement évite un mapping dépendant du provider.

### 5.2 `VectorStoreData`

```csharp
[VectorStoreData]
public required string Description { get; init; }
```

Cette propriété contient une donnée classique retournée lors de la recherche.

Les propriétés déclarées avec `IsIndexed = true` peuvent être utilisées dans les
filtres :

```csharp
[VectorStoreData(IsIndexed = true)]
public required string City { get; init; }
```

### 5.3 `VectorStoreVector`

```csharp
[VectorStoreVector(
    Dimensions: 768,
    DistanceFunction = DistanceFunction.CosineDistance,
    IndexKind = IndexKind.Hnsw)]
public ReadOnlyMemory<float>? DescriptionEmbedding { get; set; }
```

Cette propriété contient l'embedding de la description.

- `Dimensions` doit correspondre au modèle Ollama ;
- `CosineDistance` indique la métrique utilisée ;
- `Hnsw` demande un index de recherche approximative lorsque le provider le
  prend en charge.

Le tutoriel Microsoft emploie `CosineSimilarity`. Cette transposition utilise
`CosineDistance`, qui correspond à la configuration pgvector déjà utilisée dans
le projet. Une distance faible représente un meilleur résultat.

### 5.4 Pourquoi ne pas conserver `Tags` ?

Le modèle original contient un tableau `string[] Tags`. Les types de données pris
en charge varient selon les providers VectorData. Pour garder ce lab portable et
éviter qu'un tableau PostgreSQL devienne le sujet principal, la transposition
utilise deux propriétés simples et filtrables :

```text
City
Category
```

L'ajout ultérieur de tags pourra faire l'objet d'un exercice spécifique après
validation des types supportés par la version du provider pgvector.

## 6. Catalogue des hôtels

Créer `Data/HotelsCatalog.cs` :

```csharp
namespace DotNetIALabs.Data;

public sealed record HotelSeed(
    long HotelId,
    string HotelName,
    string Description,
    string City,
    string Category);

public static class HotelsCatalog
{
    public static IReadOnlyList<HotelSeed> All { get; } =
    [
        new(
            1,
            "Seaside Retreat",
            "Un hôtel paisible situé sur la côte, avec une vue sur " +
            "l'océan et un accès rapide à la plage.",
            "Essaouira",
            "Beach"),
        new(
            2,
            "Mountain Lodge",
            "Un lodge chaleureux situé dans les montagnes, adapté " +
            "aux randonnées et aux séjours dans la nature.",
            "Ifrane",
            "Mountain"),
        new(
            3,
            "City Centre Hotel",
            "Un hôtel moderne situé au centre-ville, proche des " +
            "entreprises, des restaurants et des transports.",
            "Casablanca",
            "City"),
        new(
            4,
            "Desert Camp",
            "Un camp confortable dans le désert proposant des " +
            "excursions, l'observation des étoiles et des activités " +
            "d'aventure.",
            "Merzouga",
            "Desert")
    ];
}
```

Les identifiants sont déterministes. Réexécuter l'initialisation met à jour les
mêmes records et ne crée pas de doublons.

## 7. Lab `OllamaPgVectorHotelsLab`

Créer `Presentation/Labs/OllamaPgVectorHotelsLab.cs` :

```csharp
using DotNetIALabs.Configuration;
using DotNetIALabs.Data;
using DotNetIALabs.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.VectorData;

namespace DotNetIALabs.Presentation.Labs;

public sealed class OllamaPgVectorHotelsLab
{
    private const string CollectionName = "ollama_hotels_v1";
    private const int DefaultResultCount = 3;

    private readonly VectorStore _vectorStore;
    private readonly IEmbeddingGenerator<string, Embedding<float>>
        _embeddingGenerator;
    private readonly AiOptions _aiOptions;
    private readonly int _embeddingDimensions;

    public OllamaPgVectorHotelsLab(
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

        await collection.EnsureCollectionExistsAsync(cancellationToken);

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

            await collection.UpsertAsync(hotel, cancellationToken);

            Console.WriteLine(
                $"Stored hotel {hotel.HotelId}: {hotel.HotelName}.");
        }

        Console.WriteLine(
            $"Collection '{CollectionName}' initialized with " +
            $"{HotelsCatalog.All.Count} hotels.");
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
            Console.WriteLine($"Hotel {hotelId} not found.");
            return;
        }

        DisplayHotel(hotel);
    }

    public async Task DisplayHotelsAsync(
        IEnumerable<long> hotelIds,
        CancellationToken cancellationToken)
    {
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
        if (string.IsNullOrWhiteSpace(city))
        {
            throw new ArgumentException(
                "La ville est obligatoire.",
                nameof(city));
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            throw new ArgumentException(
                "La recherche est obligatoire.",
                nameof(query));
        }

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
        if (skip < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(skip));
        }

        if (top <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(top));
        }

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

        Console.WriteLine($"Hotel {hotelId} deleted.");
    }

    public async Task DeleteCollectionAsync(
        CancellationToken cancellationToken)
    {
        VectorStoreCollection<long, HotelRecord> collection =
            GetCollection();

        await collection.EnsureCollectionDeletedAsync(cancellationToken);

        Console.WriteLine($"Collection '{CollectionName}' deleted.");
    }

    private VectorStoreCollection<long, HotelRecord> GetCollection() =>
        _vectorStore.GetCollection<long, HotelRecord>(CollectionName);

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

    private static void DisplayHotel(HotelRecord hotel)
    {
        Console.WriteLine(
            $"{hotel.HotelId} - {hotel.HotelName}\n" +
            $"Ville     : {hotel.City}\n" +
            $"Catégorie : {hotel.Category}\n" +
            $"Description: {hotel.Description}");
    }
}
```

## 8. Explication du code

### 8.1 Injection de `VectorStore`

```csharp
VectorStore vectorStore
```

La classe ne dépend pas directement de `PostgresVectorStore`. Elle utilise
l'abstraction commune de `Microsoft.Extensions.VectorData`.

L'implémentation pgvector est choisie dans la composition DI :

```csharp
services.AddPostgresVectorStore(...);
```

### 8.2 Injection du générateur Ollama

```csharp
IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator
```

Avec `AI:Provider = Ollama`, la fabrique existante retourne un
`OllamaApiClient` configuré avec `EmbeddingModel`.

Le lab ne doit donc pas instancier lui-même `OllamaApiClient`.

### 8.3 Obtention de la collection

```csharp
_vectorStore.GetCollection<long, HotelRecord>(
    "ollama_hotels_v1");
```

Le type fournit le schéma et le nom désigne la collection physique. Pour le
provider PostgreSQL, cette collection correspond à une table et à ses index.

La méthode peut être rappelée après un redémarrage. Elle ne dépend pas d'un objet
créé pendant l'initialisation.

### 8.4 Création de la collection

```csharp
await collection.EnsureCollectionExistsAsync(cancellationToken);
```

Cette opération est exécutée par la commande d'initialisation. Le provider crée
la collection à partir des attributs de `HotelRecord`.

La commande de recherche appelle plutôt `CollectionExistsAsync`. Elle ne doit
pas créer silencieusement une collection vide.

### 8.5 Upsert

```csharp
await collection.UpsertAsync(hotel, cancellationToken);
```

- si `HotelId` n'existe pas, le record est inséré ;
- si `HotelId` existe, le record est mis à jour.

Les mêmes données peuvent donc être réinitialisées sans duplication.

### 8.6 Récupération par clé

```csharp
HotelRecord? hotel = await collection.GetAsync(1L, ...);
```

Cette opération est comparable à une recherche relationnelle par clé primaire.
Elle ne réalise pas de comparaison vectorielle.

### 8.7 Recherche vectorielle

La question et les descriptions doivent être vectorisées avec le même modèle :

```csharp
ReadOnlyMemory<float> queryEmbedding =
    await GenerateVectorAsync(query, cancellationToken);
```

Puis :

```csharp
collection.SearchAsync(queryEmbedding, top: 3, ...);
```

Avec `CosineDistance`, la plus petite distance représente normalement le
meilleur résultat.

### 8.8 Filtre

```csharp
Filter = hotel => hotel.City == city
```

Le filtre réduit d'abord les records admissibles. La comparaison vectorielle
classe ensuite les records restants.

La propriété filtrée doit être déclarée avec `IsIndexed = true`.

### 8.9 Pagination

```csharp
Skip = skip
```

`Skip` permet d'ignorer un nombre de résultats. Cette approche est pédagogique ;
une pagination profonde peut être coûteuse avec de grandes collections.

### 8.10 `IncludeVectors = false`

Les résultats n'ont pas besoin de retourner les 768 valeurs de l'embedding.
Exclure les vecteurs réduit le volume transféré et la désérialisation.

## 9. Injection de dépendances

Le projet enregistre déjà le générateur et le magasin pgvector dans
`Infrastructure/DependencyInjection.cs`.

Ajouter uniquement :

```csharp
services.AddSingleton<OllamaPgVectorHotelsLab>();
```

Le lab peut être singleton puisqu'il ne conserve aucun état de collection
modifiable. Chaque opération obtient une nouvelle référence logique vers la
collection persistée.

## 10. Modification du menu

Injecter le lab dans `ConsoleChatRunner` :

```csharp
public sealed class ConsoleChatRunner(
    IOptions<AiOptions> aiOptions,
    ChatLabs chatLabs,
    VectorSearchLab vectorSearchLab,
    OllamaPgVectorHotelsLab ollamaPgVectorHotelsLab,
    FunctionsCallLabs functionCallLab,
    PromptPrincipalesLabs promptPrincipalesLabs,
    ChatBotLabs chatBotLabs,
    RAGLabs rAGLabs)
```

Ajouter deux commandes distinctes. Les numéros sont indicatifs :

```csharp
case "27":
    await ollamaPgVectorHotelsLab.InitializeAsync(cancellationToken);
    break;

case "28":
    await ollamaPgVectorHotelsLab.RunSearchAsync(cancellationToken);
    break;
```

Ajouter les libellés :

```csharp
Console.WriteLine(
    "27. Initialiser les hôtels avec Ollama et pgvector");
Console.WriteLine(
    "28. Rechercher des hôtels dans pgvector");
```

Remplacer le message de choix invalide fondé sur une plage codée en dur par :

```csharp
Console.WriteLine(
    $"Choix inconnu : '{choice}'. Sélectionnez un choix affiché.");
```

Les opérations `GetAsync`, filtre, pagination et suppression peuvent être
appelées temporairement depuis une méthode de démonstration ou exposées dans un
sous-menu après validation du flux principal.

## 11. Ordre d'implémentation

### Étape 1 — Vérifier les dépendances externes

1. démarrer Ollama ;
2. vérifier le modèle `nomic-embed-text-v2-moe` ;
3. démarrer PostgreSQL ;
4. vérifier l'extension `vector` ;
5. vérifier la chaîne de connexion.

### Étape 2 — Créer le modèle

1. créer `HotelRecord.cs` ;
2. déclarer la clé et les données ;
3. déclarer le vecteur de 768 dimensions ;
4. sélectionner `CosineDistance` et HNSW ;
5. compiler.

### Étape 3 — Créer le catalogue

1. créer `HotelSeed` ;
2. ajouter les quatre hôtels ;
3. conserver des clés uniques et stables ;
4. compiler.

### Étape 4 — Implémenter l'initialisation

1. créer `OllamaPgVectorHotelsLab` ;
2. injecter `VectorStore`, `IEmbeddingGenerator` et les options ;
3. créer la collection ;
4. générer les embeddings ;
5. effectuer les upserts ;
6. inspecter PostgreSQL.

### Étape 5 — Implémenter la recherche

1. rouvrir la collection ;
2. vérifier son existence ;
3. lire une question ;
4. générer son embedding ;
5. appeler `SearchAsync` ;
6. afficher les hôtels et leurs distances.

### Étape 6 — Ajouter les autres opérations du tutoriel

1. récupération simple par clé ;
2. récupération d'un lot de clés ;
3. filtre par ville ;
4. pagination avec `Skip` ;
5. suppression d'un hôtel ;
6. suppression contrôlée de la collection.

### Étape 7 — Configurer DI et le menu

1. enregistrer le lab ;
2. l'injecter dans le runner ;
3. ajouter la commande d'initialisation ;
4. ajouter la commande de recherche.

## 12. Scénarios de test

### 12.1 Initialisation

1. exécuter la commande d'initialisation ;
2. vérifier que quatre hôtels sont enregistrés ;
3. relancer l'initialisation ;
4. vérifier que le nombre de records reste égal à quatre.

### 12.2 Recherche sémantique

Questions suggérées :

```text
Je cherche un hôtel près de l'océan.
```

Résultat attendu : `Seaside Retreat`.

```text
Je veux faire des randonnées en montagne.
```

Résultat attendu : `Mountain Lodge`.

```text
Je voyage pour affaires et je veux être au centre-ville.
```

Résultat attendu : `City Centre Hotel`.

### 12.3 Recherche après redémarrage

1. initialiser la collection ;
2. quitter complètement l'application ;
3. redémarrer ;
4. lancer uniquement la recherche ;
5. vérifier que les hôtels sont retrouvés.

Ce test démontre que l'initialisation et la recherche ne partagent pas d'état en
mémoire.

### 12.4 Filtrage

Rechercher un séjour calme en limitant la ville à `Essaouira`. Aucun hôtel d'une
autre ville ne doit être retourné.

### 12.5 Récupération par clé

```csharp
await lab.DisplayHotelAsync(1L, cancellationToken);
```

Le résultat doit être `Seaside Retreat`.

### 12.6 Suppression et restauration

1. supprimer l'hôtel `4` ;
2. vérifier que `GetAsync(4)` ne retourne rien ;
3. relancer l'initialisation ;
4. vérifier que l'hôtel est restauré.

### 12.7 Collection absente

Après suppression volontaire de la collection, lancer la recherche. Le lab doit
demander d'exécuter l'initialisation au lieu de créer une table vide.

## 13. Inspection dans PostgreSQL

Lister les relations :

```sql
\dt
```

Inspecter la collection :

```sql
\d ollama_hotels_v1
```

Lister les colonnes si le provider applique un quoting ou un mapping particulier :

```sql
SELECT column_name, data_type, udt_name
FROM information_schema.columns
WHERE table_name = 'ollama_hotels_v1'
ORDER BY ordinal_position;
```

Afficher les données :

```sql
SELECT *
FROM ollama_hotels_v1
ORDER BY 1;
```

Si nécessaire :

```sql
SELECT *
FROM "ollama_hotels_v1"
ORDER BY 1;
```

Utiliser `\d` avant d'écrire des requêtes dépendant des noms physiques de
colonnes.

## 14. Génération automatique des embeddings

La formation présente également la génération automatique. Dans cette approche,
la propriété vectorielle contient le texte source et le `VectorStore` utilise le
`IEmbeddingGenerator` configuré :

```csharp
[VectorStoreVector(Dimensions: 768)]
public required string DescriptionForEmbedding { get; init; }
```

La transposition proposée conserve volontairement une propriété
`ReadOnlyMemory<float>` et appelle explicitement Ollama :

```csharp
hotel.DescriptionEmbedding =
    await GenerateVectorAsync(hotel.Description, cancellationToken);
```

Cette variante est préférable pour ce lab pédagogique, car elle rend visibles :

- l'appel au modèle d'embedding ;
- le vecteur produit ;
- le contrôle de dimension ;
- la différence entre le contenu et son embedding.

Une variante utilisant la génération automatique pourra être réalisée ensuite.

## 15. Recherche hybride

La formation évoque la recherche hybride, qui combine :

```text
recherche vectorielle + recherche textuelle
```

Elle ne doit pas être ajoutée au premier passage. Sa disponibilité dépend du
provider et de ses interfaces, notamment `IKeywordHybridSearchable<TRecord>`.

Il faut d'abord valider la recherche vectorielle, les filtres et la persistance.

## 16. Suppression destructive

La méthode :

```csharp
EnsureCollectionDeletedAsync
```

supprime toute la collection. Elle ne doit pas être appelée automatiquement au
démarrage ou à la fermeture du lab.

Elle doit uniquement être exposée dans une commande explicitement destructive,
avec confirmation ou dans un environnement de test.

## 17. Erreurs fréquentes

### Ollama inaccessible

```powershell
ollama list
ollama serve
```

Vérifier également `AI:Providers:Ollama:Endpoint`.

### Modèle absent

```powershell
ollama pull nomic-embed-text-v2-moe
```

### Dimension incorrecte

Le modèle `HotelRecord` et la configuration doivent déclarer la même dimension.
Une table créée avec une ancienne dimension ne sera pas automatiquement migrée.

Créer une collection versionnée, par exemple :

```text
ollama_hotels_v2
```

puis réinitialiser les hôtels.

### Relation inexistante

La recherche a probablement été exécutée avant l'initialisation ou sur une autre
base PostgreSQL.

### `Method not found`

Inspecter les versions :

```powershell
dotnet list .\DotNetIALabs\DotNetIALabs.csproj package --include-transitive
```

Vérifier la compatibilité entre les abstractions VectorData et le provider
pgvector.

### Filtre non supporté

Vérifier que la propriété est déclarée avec `IsIndexed = true` et que
l'expression utilisée est prise en charge par la version du provider.

## 18. Vérification du projet

```powershell
dotnet restore .\DotNetIALabs\DotNetIALabs.csproj
dotnet build .\DotNetIALabs\DotNetIALabs.csproj --no-restore
dotnet run --project .\DotNetIALabs\DotNetIALabs.csproj
```

## 19. Ce lab prépare la suite

Le résultat pédagogique est :

```text
modèle HotelRecord partagé
        |
        +-> commande d'initialisation
        |
        `-> commande de recherche
                    |
                PostgreSQL
```

La même technique pourra ensuite être appliquée à :

```text
HotelRecord
    -> RagChunkRecord

HotelsCatalog
    -> lecteurs PDF/Markdown + chunker

InitializeAsync
    -> IDataIngestionService

RunSearchAsync
    -> IVectorSearchService
```

Le lab démontre ainsi qu'il n'est pas nécessaire de conserver un writer, un
pipeline ou un objet `DataIngestionExecution` entre l'écriture et la recherche.

## 20. Critères de fin

Le lab est terminé lorsque :

- `HotelRecord` définit clairement la clé, les données et le vecteur ;
- Ollama génère un embedding de 768 dimensions pour chaque description ;
- pgvector crée et conserve `ollama_hotels_v1` ;
- l'initialisation est réexécutable sans duplication ;
- `GetAsync` récupère un hôtel par sa clé ;
- `SearchAsync` retrouve les hôtels pertinents ;
- le filtre par ville fonctionne ;
- les vecteurs ne sont pas renvoyés inutilement dans les résultats ;
- la recherche fonctionne après redémarrage ;
- la suppression d'un record et sa restauration sont vérifiées ;
- la suppression complète de la collection reste une action explicite ;
- les autres labs ne sont pas modifiés fonctionnellement.

## 21. Charge indicative

| Travail | Estimation |
|---|---:|
| Vérification Ollama et PostgreSQL | 30 à 60 min |
| Création de `HotelRecord` et du catalogue | 1 h |
| Initialisation et upsert | 1 à 2 h |
| Recherche interactive | 1 h |
| Lecture, filtre et pagination | 1 à 2 h |
| DI et menu | 30 à 60 min |
| Tests après redémarrage et corrections | 1 à 2 h |
| **Total** | **6 à 10 h** |
