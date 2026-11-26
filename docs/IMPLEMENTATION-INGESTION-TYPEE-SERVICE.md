# Version 1 — Implémentation d'une ingestion typée avec un service dédié

## 1. Objectif

Ce document décrit la première version, volontairement simple et opérationnelle,
d'une ingestion de documents reposant sur :

- `Microsoft.Extensions.DataIngestion` pour lire, enrichir et découper les documents ;
- un modèle de données fortement typé `RagChunkRecord` ;
- Ollama ou un autre fournisseur configuré via `IEmbeddingGenerator` ;
- PostgreSQL avec pgvector pour stocker les chunks et leurs embeddings ;
- un service `IDataIngestionService` injectable dans les différents labs ;
- une collection persistante pouvant être rouverte ultérieurement par un service de recherche.

L'objectif pédagogique de cette version est de maîtriser un flux complet avant
d'ajouter la traçabilité des pages, l'OCR, l'ingestion incrémentale complète et
le service de recherche. Le modèle reste néanmoins évolutif : ces ajouts ne
nécessiteront pas de remettre en cause le service d'ingestion ni les contrats
utilisés par les labs.

L'objectif architectural est le suivant :

```text
Lab Markdown ─┐
              ├──> IDataIngestionService
Lab PDF ──────┘             |
                            v
                  IngestionPipeline<string>
                            |
                            v
                  PgVectorRagChunkWriter
                            |
                            v
          VectorStoreCollection<string, RagChunkRecord>
                            |
                            v
                    PostgreSQL/pgvector
```

Le service d'ingestion retourne uniquement un rapport. Il ne conserve ni le
pipeline, ni le writer, ni une collection en mémoire après l'exécution.

```text
Ingestion -> PostgreSQL <- future recherche
```

## 2. Périmètre

### Version 1 — flux minimal

Cette implémentation couvre uniquement le socle nécessaire :

- les documents Markdown avec `MarkdownReader` ;
- les PDF textuels avec `PdfDocumentReader` ;
- le chunking sémantique ;
- la génération facultative d'un résumé par chunk ;
- la génération automatique des embeddings par le vector store ;
- l'écriture de records typés dans pgvector ;
- l'injection de dépendances ;
- un rapport d'ingestion par document ;
- la migration des deux labs existants.

Le record stocké contient les propriétés minimales permettant de retrouver la
source, d'ordonner les chunks, d'afficher leur texte et de réaliser une future
recherche vectorielle :

```text
Id + DocumentId + SourcePath + DocumentType + ChunkIndex
   + Content + Summary + EmbeddingSource
```

`Context` est conservé comme propriété facultative, car il est déjà produit par
le chunker et améliore le contexte sans complexifier le flux.

`EmbeddingSource` contient le texte à vectoriser. Le vector store appelle
automatiquement le `IEmbeddingGenerator` configuré et stocke le vecteur produit
dans pgvector. Le writer ne manipule pas directement les valeurs numériques du
vecteur.

Cette étape ne couvre pas encore :

- `IVectorSearchService` ;
- la génération d'une réponse RAG ;
- l'OCR des PDF scannés ;
- la suppression complète des anciens chunks lorsqu'un document réingéré produit
  moins de chunks ;
- l'ingestion parallèle de plusieurs documents ;
- une file de travaux pour une future Web API.

Ces limites sont explicitées dans les dernières sections.

## 3. Situation actuelle à corriger

Les méthodes Markdown et PDF de `RAGLabs` construisent actuellement chacune :

- leur logger factory ;
- leurs options de chat ;
- le tokenizer ;
- le chunker ;
- l'enrichisseur de résumé ;
- `VectorStoreWriter<string>` ;
- `IngestionPipeline<string>` ;
- la boucle de contrôle des résultats.

Le writer actuel crée une collection dynamique :

```csharp
VectorStoreCollection<object, Dictionary<string, object?>>
```

Cette collection est ensuite obtenue directement depuis :

```csharp
writer.VectorStoreCollection
```

La cible remplace ce couplage par :

```csharp
VectorStoreCollection<string, RagChunkRecord>
```

Le projet contient déjà une première ébauche de :

- `DataIngestionOptions` ;
- `DataIngestionOptionsValidator` ;
- `DataIngestionRequest` ;
- `DataIngestionReport` ;
- `IDataIngestionService`.

L'implémentation ci-dessous consolide et corrige ces fichiers. En particulier,
`IDataIngestionService` doit être une interface, et les types de rapport doivent
rester dans le namespace `DotNetIALabs.Infrastructure.DataIngestion`.

## 4. Structure cible

```text
DotNetIALabs/
|-- Configuration/
|   |-- DataIngestionOptions.cs
|   `-- DataIngestionOptionsValidator.cs
|-- Infrastructure/
|   |-- DataIngestion/
|   |   |-- IDataIngestionService.cs
|   |   |-- DataIngestionRequest.cs
|   |   |-- DataIngestionReport.cs
|   |   |-- DataIngestionService.cs
|   |   |-- PgVectorRagChunkWriter.cs
|   |   |-- RagChunkCollectionDefinition.cs
|   |   `-- SingleChunkSummaryEnricher.cs
|   |-- DependencyInjection.cs
|   `-- PdfDocumentReader.cs
|-- Models/
|   `-- RagChunkRecord.cs
|-- Presentation/
|   `-- Labs/
|       `-- RAGLabs.cs
`-- appsettings.json
```

Le writer est un détail interne de l'infrastructure. Il n'est pas injecté dans
les labs et ne nécessite pas d'interface supplémentaire pour cette première
version.

## 5. Étape 1 — Injecter et utiliser les options d'ingestion

Le projet contient déjà `DataIngestionOptions` et
`DataIngestionOptionsValidator`. En revanche, au moment de la rédaction de ce
document, leur liaison à `appsettings.json` n'est pas encore enregistrée dans
`DependencyInjection.AddInfrastructure`.

Le flux de configuration à obtenir est le suivant :

```text
appsettings.json
      |
      v
section DataIngestion
      |
      v
AddOptions<DataIngestionOptions>() + validation au démarrage
      |
      v
IOptions<DataIngestionOptions>
      |
      v
DataIngestionService
      |
      +-- nom de collection
      +-- tokenizer
      +-- taille et chevauchement des chunks
      `-- activation des résumés
```

### 5.1 Aligner les options existantes avec la version 1

Dans `Configuration/DataIngestionOptions.cs`, conserver les propriétés déjà
présentes, mais utiliser le nom de collection typée :

```csharp
namespace DotNetIALabs.Configuration;

public sealed class DataIngestionOptions
{
    public const string SectionName = "DataIngestion";

    public string CollectionName { get; init; } = "rag_chunks_v1";
    public string TokenizerEncoding { get; init; } = "o200k_base";
    public int MaxTokensPerChunk { get; init; } = 400;
    public int OverlapTokens { get; init; }
    public bool EnableSummaries { get; init; } = true;
}
```

Le nom `rag_chunks_v1` évite de réutiliser la table dynamique créée par
l'ancien `VectorStoreWriter<string>` avec un schéma différent.

L'option `IncrementalIngestion` actuellement présente peut être retirée de cette
version. Les clés déterministes empêchent les doublons aux mêmes positions,
mais le service ne supprime pas encore les anciens chunks de fin lorsqu'un
document raccourcit. Conserver cette option donnerait l'impression qu'une
synchronisation incrémentale complète est déjà disponible.

### 5.2 Configurer `appsettings.json`

Utiliser la section suivante :

```json
{
  "DataIngestion": {
    "CollectionName": "rag_chunks_v1",
    "TokenizerEncoding": "o200k_base",
    "MaxTokensPerChunk": 400,
    "OverlapTokens": 0,
    "EnableSummaries": true
  }
}
```

La section `AI` continue de déterminer le fournisseur actif, le modèle
d'embeddings et sa dimension. La chaîne de connexion PostgreSQL reste dans
`ConnectionStrings:VectorStore`.

### 5.3 Enregistrer les options dans l'injection de dépendances

Dans `Infrastructure/DependencyInjection.cs`, le namespace suivant est déjà
importé :

```csharp
using DotNetIALabs.Configuration;
using Microsoft.Extensions.Options;
```

Ajouter la liaison de `DataIngestionOptions` juste après celle de `AiOptions` :

```csharp
services
    .AddOptions<AiOptions>()
    .Bind(configuration.GetSection(AiOptions.SectionName))
    .ValidateOnStart();

services
    .AddOptions<DataIngestionOptions>()
    .Bind(configuration.GetSection(DataIngestionOptions.SectionName))
    .ValidateOnStart();
```

Enregistrer ensuite les deux validateurs :

```csharp
services.AddSingleton<IValidateOptions<AiOptions>, AiOptionsValidator>();

services.AddSingleton<
    IValidateOptions<DataIngestionOptions>,
    DataIngestionOptionsValidator>();
```

`Bind(...)` copie les valeurs de la section `DataIngestion` vers l'objet typé.
`ValidateOnStart()` demande au Generic Host d'exécuter le validateur au
démarrage, avant le lancement d'un lab. Une collection vide ou une taille de
chunk invalide produit ainsi une `OptionsValidationException` immédiatement.

Le validateur doit rester local : il valide les valeurs mais n'appelle ni
Ollama ni PostgreSQL.

### 5.4 Injecter les options dans `DataIngestionService`

Le service reçoit les deux groupes d'options par son constructeur primaire :

```csharp
internal sealed class DataIngestionService(
    IChatClient chatClient,
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    VectorStore vectorStore,
    IOptions<AiOptions> aiOptions,
    IOptions<DataIngestionOptions> ingestionOptions,
    ILoggerFactory loggerFactory,
    ILogger<DataIngestionService> logger)
    : IDataIngestionService
```

Au début de `IngestAsync`, récupérer les valeurs typées :

```csharp
DataIngestionOptions options = ingestionOptions.Value;
AiOptions activeAiOptions = aiOptions.Value;

int embeddingDimensions =
    Helpers.GetActiveEmbeddingDimensions(activeAiOptions);
```

`IOptions<T>` convient ici : la configuration est validée au démarrage et n'a
pas besoin d'être rechargée pendant l'exécution de cette application console.
`IOptionsMonitor<T>` ne serait utile que si une future application devait
réagir aux modifications de configuration sans redémarrage.

### 5.5 Utilisation de chaque option

| Option | Composant utilisateur | Effet |
|---|---|---|
| `CollectionName` | `PgVectorRagChunkWriter` et rapport | choisit la collection pgvector typée |
| `TokenizerEncoding` | `TiktokenTokenizer` | sélectionne l'encodage de tokenisation |
| `MaxTokensPerChunk` | `IngestionChunkerOptions` | limite la taille d'un chunk |
| `OverlapTokens` | `IngestionChunkerOptions` | conserve un chevauchement entre chunks |
| `EnableSummaries` | `ConfigureChunkProcessors` | ajoute ou non l'enrichisseur de résumé |
| dimension active dans `AiOptions` | définition de collection et writer | fixe la dimension de la colonne vectorielle |
| `Generation.MaxOutputTokens` | `ChatOptions` | limite la sortie de l'enrichisseur de résumé |
| générateur d'embeddings actif | chunker et vector store | découpage sémantique et génération automatique des vecteurs |

Le code d'utilisation correspondant est :

```csharp
ChatOptions enrichmentChatOptions = new()
{
    Temperature = 0,
    Seed = 42,
    MaxOutputTokens = activeAiOptions.Generation.MaxOutputTokens
};

Tokenizer tokenizer = TiktokenTokenizer.CreateForEncoding(
    options.TokenizerEncoding);

IngestionChunkerOptions chunkerOptions = new(tokenizer)
{
    MaxTokensPerChunk = options.MaxTokensPerChunk,
    OverlapTokens = options.OverlapTokens
};

PgVectorRagChunkWriter writer = new(
    vectorStore,
    options.CollectionName,
    request.DocumentType,
    embeddingDimensions);

using IngestionPipeline<string> pipeline = new(
    request.DocumentReader,
    chunker,
    writer,
    loggerFactory: loggerFactory);

ConfigureChunkProcessors(
    pipeline,
    options,
    enrichmentChatOptions);
```

`ConfigureChunkProcessors` consulte `options.EnableSummaries` et retourne sans
ajouter de processeur lorsque les résumés sont désactivés.

Le `IEmbeddingGenerator` reste injecté dans `DataIngestionService` pour le
`SemanticSimilarityChunker`. En revanche, il n'est pas transmis au writer. Le
`VectorStore` le possède déjà via `PostgresVectorStoreOptions` et l'utilise
automatiquement lorsque `EmbeddingSource` est envoyé à `UpsertAsync`.

Les labs ne lisent pas directement `IOptions<DataIngestionOptions>`. Ils
injectent uniquement `IDataIngestionService`. La configuration du pipeline
reste ainsi centralisée dans le service.

### 5.6 Afficher correctement les erreurs de validation

`Program.cs` intercepte déjà `OptionsValidationException`, mais son message
indique uniquement que la configuration IA est invalide. Puisque cette
exception peut maintenant provenir de `AiOptions` ou de
`DataIngestionOptions`, rendre le message générique :

```csharp
catch (OptionsValidationException exception)
{
    Console.Error.WriteLine("La configuration est invalide :");

    foreach (string failure in exception.Failures)
    {
        Console.Error.WriteLine($"- {failure}");
    }

    Environment.ExitCode = 1;
}
```

Le préfixe de chaque erreur fourni par les validateurs, par exemple
`DataIngestion:CollectionName`, permet d'identifier la section concernée.

## 6. Étape 2 — Créer le modèle typé

Créer `Models/RagChunkRecord.cs` :

```csharp
namespace DotNetIALabs.Models;

public sealed class RagChunkRecord
{
    public required string Id { get; init; }
    public required string DocumentId { get; init; }
    public required string SourcePath { get; init; }
    public required string DocumentType { get; init; }
    public required string Content { get; init; }
    public string? Context { get; init; }
    public string? Summary { get; init; }
    public int ChunkIndex { get; init; }
    public required string EmbeddingSource { get; init; }
}
```

### 6.1 Rôle des propriétés

| Propriété | Utilisation |
|---|---|
| `Id` | clé déterministe du chunk |
| `DocumentId` | identifiant logique du document, filtrable |
| `SourcePath` | chemin ou URI de la source |
| `DocumentType` | `Markdown`, `PDF`, puis d'autres formats |
| `Content` | texte utilisé par la recherche et le futur RAG |
| `Context` | contexte produit par le chunker, par exemple des titres |
| `Summary` | résumé généré par l'enrichisseur |
| `ChunkIndex` | ordre du chunk dans le document |
| `EmbeddingSource` | texte automatiquement transformé en vecteur par le vector store |

`Content` doit rester une propriété de données distincte. Une propriété
vectorielle automatique sert d'entrée au générateur, mais le provider ne garantit
pas de restituer ensuite le texte source ou le vecteur généré lors d'un
`GetAsync`. Le futur RAG récupérera donc le texte depuis `Content`.

`PageNumber` n'est pas inclus dans cette première version, car
`IngestionChunk<string>` n'expose pas directement une page. Il pourra être ajouté
lorsque le reader et le chunker propageront cette information dans une métadonnée
dont le nom et le type sont garantis.

### 6.2 Pourquoi ne pas utiliser les attributs ?

Le projet peut utiliser plusieurs fournisseurs :

```text
Ollama      -> actuellement 768 dimensions
OpenAI      -> actuellement 1536 dimensions
AzureOpenAI -> actuellement 1536 dimensions
```

Coder la dimension dans :

```csharp
[VectorStoreVector(Dimensions: 768)]
```

rendrait le modèle dépendant d'Ollama. La définition de collection sera donc
construite à l'exécution avec la dimension du fournisseur actif.

## 7. Étape 3 — Définir le schéma commun de la collection

Créer
`Infrastructure/DataIngestion/RagChunkCollectionDefinition.cs` :

```csharp
using DotNetIALabs.Models;
using Microsoft.Extensions.VectorData;

namespace DotNetIALabs.Infrastructure.DataIngestion;

internal static class RagChunkCollectionDefinition
{
    public static VectorStoreCollectionDefinition Create(
        int embeddingDimensions)
    {
        if (embeddingDimensions <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(embeddingDimensions));
        }

        return new VectorStoreCollectionDefinition
        {
            Properties =
            [
                new VectorStoreKeyProperty(
                    nameof(RagChunkRecord.Id),
                    typeof(string)),

                new VectorStoreDataProperty(
                    nameof(RagChunkRecord.DocumentId),
                    typeof(string))
                {
                    IsIndexed = true
                },

                new VectorStoreDataProperty(
                    nameof(RagChunkRecord.SourcePath),
                    typeof(string)),

                new VectorStoreDataProperty(
                    nameof(RagChunkRecord.DocumentType),
                    typeof(string))
                {
                    IsIndexed = true
                },

                new VectorStoreDataProperty(
                    nameof(RagChunkRecord.Content),
                    typeof(string)),

                new VectorStoreDataProperty(
                    nameof(RagChunkRecord.Context),
                    typeof(string)),

                new VectorStoreDataProperty(
                    nameof(RagChunkRecord.Summary),
                    typeof(string)),

                new VectorStoreDataProperty(
                    nameof(RagChunkRecord.ChunkIndex),
                    typeof(int)),

                new VectorStoreVectorProperty(
                    nameof(RagChunkRecord.EmbeddingSource),
                    typeof(string),
                    embeddingDimensions)
                {
                    DistanceFunction = DistanceFunction.CosineDistance,
                    IndexKind = IndexKind.Hnsw
                }
            ]
        };
    }
}
```

Cette définition est le contrat commun entre l'écriture et la future recherche.
Le futur `IVectorSearchService` devra appeler la même méthode `Create`.

Il ne faudra pas dupliquer ce schéma dans deux services.

Le type `string` d'`EmbeddingSource` active la génération automatique. Le
`PostgresVectorStore` utilise son générateur par défaut pour convertir cette
chaîne en vecteur avant l'écriture. La colonne PostgreSQL reste une colonne
`vector(embeddingDimensions)` : le texte n'est pas stocké à la place du vecteur.

### 7.1 Jalon pédagogique — valider le record typé avant le pipeline

Avant de construire `PgVectorRagChunkWriter` et le service complet, effectuer
une validation manuelle isolée. Ce jalon permet de vérifier séparément :

- la génération automatique d'un embedding pendant l'upsert ;
- la création de la collection typée ;
- l'upsert d'un `RagChunkRecord` ;
- la relecture du record par sa clé ;
- la recherche avec une question textuelle, elle aussi vectorisée automatiquement.

La méthode suivante peut être ajoutée temporairement dans un lab de validation,
puis supprimée lorsque le test est concluant :

```csharp
private static async Task ValidateTypedCollectionAsync(
    VectorStore vectorStore,
    string collectionName,
    int embeddingDimensions,
    CancellationToken cancellationToken)
{
    const string text = "Data ingestion prepares documents for AI search.";

    VectorStoreCollectionDefinition definition =
        RagChunkCollectionDefinition.Create(embeddingDimensions);

    VectorStoreCollection<string, RagChunkRecord> collection =
        vectorStore.GetCollection<string, RagChunkRecord>(
            collectionName,
            definition);

    await collection.EnsureCollectionExistsAsync(cancellationToken);

    RagChunkRecord record = new()
    {
        Id = "manual-check-001",
        DocumentId = "manual-check",
        SourcePath = "manual-check",
        DocumentType = "Test",
        Content = text,
        Context = null,
        Summary = null,
        ChunkIndex = 0,
        EmbeddingSource = text
    };

    // Le vector store génère ici l'embedding automatiquement.
    await collection.UpsertAsync(record, cancellationToken);

    RagChunkRecord? stored = await collection.GetAsync(
        record.Id,
        cancellationToken: cancellationToken);

    if (stored is null || stored.Content != text)
    {
        throw new InvalidOperationException(
            "Le record typé n'a pas pu être relu depuis pgvector.");
    }

    bool found = false;

    // Le vector store génère également le vecteur de la requête.
    await foreach (VectorSearchResult<RagChunkRecord> result in
        collection.SearchAsync(
            "How is data prepared for AI?",
            top: 1,
            cancellationToken: cancellationToken))
    {
        found = result.Record.Id == record.Id;
        break;
    }

    if (!found)
    {
        throw new InvalidOperationException(
            "La recherche vectorielle automatique n'a pas retrouvé le record.");
    }
}
```

Ne poursuivre vers le pipeline que lorsque ce test fonctionne. Ainsi, une erreur
ultérieure pourra être attribuée au pipeline ou au mapping des chunks, plutôt
qu'à la connexion pgvector ou au schéma typé.

Le test ne cherche pas à relire le vecteur numérique. Il vérifie son existence
indirectement en exécutant une recherche vectorielle textuelle avec succès.

## 8. Étape 4 — Créer le writer typé pgvector

Créer `Infrastructure/DataIngestion/PgVectorRagChunkWriter.cs` :

```csharp
using DotNetIALabs.Models;
using Microsoft.Extensions.DataIngestion;
using Microsoft.Extensions.VectorData;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DotNetIALabs.Infrastructure.DataIngestion;

internal sealed class PgVectorRagChunkWriter
    : IngestionChunkWriter<string>
{
    private const string SummaryMetadataKey = "summary";

    private readonly VectorStoreCollection<string, RagChunkRecord>
        _collection;
    private readonly string _documentType;

    public PgVectorRagChunkWriter(
        VectorStore vectorStore,
        string collectionName,
        string documentType,
        int embeddingDimensions)
    {
        ArgumentNullException.ThrowIfNull(vectorStore);

        if (string.IsNullOrWhiteSpace(collectionName))
        {
            throw new ArgumentException(
                "Collection name is required.",
                nameof(collectionName));
        }

        if (string.IsNullOrWhiteSpace(documentType))
        {
            throw new ArgumentException(
                "Document type is required.",
                nameof(documentType));
        }

        if (embeddingDimensions <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(embeddingDimensions));
        }

        _documentType = documentType;

        VectorStoreCollectionDefinition definition =
            RagChunkCollectionDefinition.Create(embeddingDimensions);

        _collection = vectorStore.GetCollection<string, RagChunkRecord>(
            collectionName,
            definition);
    }

    public override async Task WriteAsync(
        IAsyncEnumerable<IngestionChunk<string>> chunks,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chunks);

        await _collection.EnsureCollectionExistsAsync(cancellationToken);

        Dictionary<string, int> nextChunkIndexByDocument = new(
            StringComparer.OrdinalIgnoreCase);

        List<RagChunkRecord> records = [];

        await foreach (IngestionChunk<string> chunk in
            chunks.WithCancellation(cancellationToken))
        {
            string documentId = chunk.Document.Identifier;

            int chunkIndex = nextChunkIndexByDocument.GetValueOrDefault(
                documentId);

            nextChunkIndexByDocument[documentId] = chunkIndex + 1;

            records.Add(new RagChunkRecord
            {
                Id = CreateChunkId(documentId, chunkIndex),
                DocumentId = documentId,
                SourcePath = documentId,
                DocumentType = _documentType,
                Content = chunk.Content,
                Context = chunk.Context,
                Summary = GetSummary(chunk),
                ChunkIndex = chunkIndex,
                EmbeddingSource = chunk.Content
            });
        }

        if (records.Count > 0)
        {
            // Le vector store génère automatiquement les embeddings de tout le
            // lot, puis écrit les records dans pgvector.
            await _collection.UpsertAsync(records, cancellationToken);
        }
    }

    private static string? GetSummary(IngestionChunk<string> chunk)
    {
        if (!chunk.Metadata.TryGetValue(
                SummaryMetadataKey,
                out object? value) ||
            value is null)
        {
            return null;
        }

        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static string CreateChunkId(
        string documentId,
        int chunkIndex)
    {
        string source = $"{documentId}\n{chunkIndex}";
        byte[] bytes = Encoding.UTF8.GetBytes(source);
        byte[] hash = SHA256.HashData(bytes);

        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
```

### 8.1 Responsabilité de la génération automatique

`PgVectorRagChunkWriter` construit uniquement les records typés. Il ne dépend
pas directement de `IEmbeddingGenerator` et ne contient aucun appel à
`GenerateAsync`.

Lors de l'appel à `UpsertAsync`, le provider détecte que `EmbeddingSource` est
une propriété vectorielle de type `string`. Il transmet les textes au générateur
configuré dans `PostgresVectorStoreOptions`, puis écrit les vecteurs retournés
dans pgvector.

L'overload par lot est utilisé afin que le provider puisse générer les
embeddings du document en une seule opération, plutôt que d'effectuer un appel
par chunk. Le texte original reste disponible dans `Content`, tandis que
`EmbeddingSource` représente seulement l'entrée de la vectorisation.

Cette organisation suit la recommandation Microsoft consistant à configurer le
générateur sur le vector store et à utiliser une propriété vectorielle contenant
la donnée source : [Vector properties and embedding generation](https://learn.microsoft.com/dotnet/ai/vector-stores/embedding-generation).

### 8.2 Pourquoi une clé déterministe ?

La clé dépend de :

```text
DocumentId + position du chunk
```

Réingérer un document produit donc les mêmes clés pour les mêmes positions et
`UpsertAsync` met à jour les records existants.

Ne pas employer `Guid.NewGuid()` : chaque exécution créerait de nouveaux records.

### 8.3 Limite de cette première stratégie

Si un document passe de dix à huit chunks :

- les chunks `0` à `7` sont mis à jour ;
- les anciens chunks `8` et `9` restent dans la collection.

Cette limite doit être acceptée explicitement pour le premier lab. Une évolution
ultérieure ajoutera un manifeste de document ou un mécanisme de suppression par
`DocumentId` avant l'upsert.

## 9. Étape 5 — Extraire l'enrichisseur de résumé

Créer
`Infrastructure/DataIngestion/SingleChunkSummaryEnricher.cs` :

```csharp
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DataIngestion;
using Microsoft.Extensions.Logging;
using System.Runtime.CompilerServices;

namespace DotNetIALabs.Infrastructure.DataIngestion;

internal sealed class SingleChunkSummaryEnricher(
    IChatClient chatClient,
    ChatOptions chatOptions,
    ILogger<SingleChunkSummaryEnricher> logger)
    : IngestionChunkProcessor<string>
{
    public override async IAsyncEnumerable<IngestionChunk<string>> ProcessAsync(
        IAsyncEnumerable<IngestionChunk<string>> chunks,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (IngestionChunk<string> chunk in
            chunks.WithCancellation(cancellationToken))
        {
            try
            {
                ChatResponse response = await chatClient.GetResponseAsync(
                    $"""
                    Summarize the following text in one concise paragraph.
                    Return only the summary text, without JSON, a list, or commentary.

                    {chunk.Content}
                    """,
                    chatOptions,
                    cancellationToken);

                if (!string.IsNullOrWhiteSpace(response.Text))
                {
                    chunk.Metadata["summary"] = response.Text.Trim();
                }
            }
            catch (Exception exception)
                when (exception is not OperationCanceledException)
            {
                logger.LogWarning(
                    exception,
                    "The summary could not be generated for one chunk.");
            }

            yield return chunk;
        }
    }
}
```

L'enrichisseur reste tolérant aux erreurs : un échec de résumé n'empêche pas le
stockage du chunk. Le champ `Summary` sera simplement `null`.

## 10. Étape 6 — Définir les contrats du service

### 10.1 Requête

Remplacer `Infrastructure/DataIngestion/DataIngestionRequest.cs` par :

```csharp
using Microsoft.Extensions.DataIngestion;

namespace DotNetIALabs.Infrastructure.DataIngestion;

public sealed record DataIngestionRequest(
    IngestionDocumentReader DocumentReader,
    DirectoryInfo Repository,
    string SearchPattern,
    string DocumentType,
    bool EnableImageAlternativeText = false,
    bool StopOnFirstError = true);
```

Ce contrat contient uniquement les éléments qui varient entre les labs.

### 10.2 Rapport

Créer `Infrastructure/DataIngestion/DataIngestionReport.cs` :

```csharp
namespace DotNetIALabs.Infrastructure.DataIngestion;

public sealed record DocumentIngestionStatus(
    string DocumentId,
    bool Succeeded);

public sealed class DataIngestionReport
{
    public required string CollectionName { get; init; }
    public required IReadOnlyList<DocumentIngestionStatus> Documents { get; init; }

    public int ProcessedCount => Documents.Count;

    public int SucceededCount =>
        Documents.Count(document => document.Succeeded);

    public int FailedCount =>
        Documents.Count(document => !document.Succeeded);

    public bool Succeeded =>
        ProcessedCount > 0 && FailedCount == 0;
}
```

Le rapport ne retourne pas la collection et n'implémente pas `IDisposable`.

### 10.3 Interface

Remplacer le contenu de
`Infrastructure/DataIngestion/IDataIngestionService.cs` par :

```csharp
namespace DotNetIALabs.Infrastructure.DataIngestion;

public interface IDataIngestionService
{
    Task<DataIngestionReport> IngestAsync(
        DataIngestionRequest request,
        CancellationToken cancellationToken = default);
}
```

`IDataIngestionService` doit être une interface publique et non une classe vide.

## 11. Étape 7 — Implémenter `DataIngestionService`

Créer
`Infrastructure/DataIngestion/DataIngestionService.cs` :

```csharp
using DotNetIALabs.Configuration;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DataIngestion;
using Microsoft.Extensions.DataIngestion.Chunkers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.VectorData;
using Microsoft.ML.Tokenizers;

namespace DotNetIALabs.Infrastructure.DataIngestion;

internal sealed class DataIngestionService(
    IChatClient chatClient,
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    VectorStore vectorStore,
    IOptions<AiOptions> aiOptions,
    IOptions<DataIngestionOptions> ingestionOptions,
    ILoggerFactory loggerFactory,
    ILogger<DataIngestionService> logger)
    : IDataIngestionService
{
    public async Task<DataIngestionReport> IngestAsync(
        DataIngestionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);
        cancellationToken.ThrowIfCancellationRequested();

        DataIngestionOptions options = ingestionOptions.Value;
        AiOptions activeAiOptions = aiOptions.Value;

        int embeddingDimensions = Helpers.GetActiveEmbeddingDimensions(
            activeAiOptions);

        ChatOptions enrichmentChatOptions = new()
        {
            Temperature = 0,
            Seed = 42,
            MaxOutputTokens = activeAiOptions.Generation.MaxOutputTokens
        };

        Tokenizer tokenizer = TiktokenTokenizer.CreateForEncoding(
            options.TokenizerEncoding);

        IngestionChunkerOptions chunkerOptions = new(tokenizer)
        {
            MaxTokensPerChunk = options.MaxTokensPerChunk,
            OverlapTokens = options.OverlapTokens
        };

        IngestionChunker<string> chunker =
            new SemanticSimilarityChunker(
                embeddingGenerator,
                chunkerOptions);

        PgVectorRagChunkWriter writer = new(
            vectorStore,
            options.CollectionName,
            request.DocumentType,
            embeddingDimensions);

        using IngestionPipeline<string> pipeline = new(
            request.DocumentReader,
            chunker,
            writer,
            loggerFactory: loggerFactory);

        ConfigureDocumentProcessors(
            pipeline,
            request,
            enrichmentChatOptions);

        ConfigureChunkProcessors(
            pipeline,
            options,
            enrichmentChatOptions);

        List<DocumentIngestionStatus> documents = [];

        logger.LogInformation(
            "Reading {DocumentType} documents from {Repository}.",
            request.DocumentType,
            request.Repository.FullName);

        await foreach (IngestionResult result in pipeline.ProcessAsync(
            request.Repository,
            request.SearchPattern,
            cancellationToken: cancellationToken))
        {
            documents.Add(new DocumentIngestionStatus(
                result.DocumentId,
                result.Succeeded));

            logger.LogInformation(
                "Completed processing {DocumentId}. Succeeded: {Succeeded}.",
                result.DocumentId,
                result.Succeeded);

            if (!result.Succeeded && request.StopOnFirstError)
            {
                throw new InvalidOperationException(
                    $"Ingestion failed for '{result.DocumentId}'. " +
                    "Check the preceding error in the logs.");
            }
        }

        if (documents.Count == 0)
        {
            throw new InvalidOperationException(
                $"No {request.DocumentType} document matching " +
                $"'{request.SearchPattern}' was found in " +
                $"'{request.Repository.FullName}'.");
        }

        return new DataIngestionReport
        {
            CollectionName = options.CollectionName,
            Documents = documents
        };
    }

    private void ConfigureDocumentProcessors(
        IngestionPipeline<string> pipeline,
        DataIngestionRequest request,
        ChatOptions chatOptions)
    {
        if (!request.EnableImageAlternativeText)
        {
            return;
        }

        EnricherOptions enricherOptions = new(chatClient)
        {
            ChatOptions = chatOptions,
            LoggerFactory = loggerFactory
        };

        pipeline.DocumentProcessors.Add(
            new ImageAlternativeTextEnricher(enricherOptions));
    }

    private void ConfigureChunkProcessors(
        IngestionPipeline<string> pipeline,
        DataIngestionOptions options,
        ChatOptions chatOptions)
    {
        if (!options.EnableSummaries)
        {
            return;
        }

        pipeline.ChunkProcessors.Add(
            new SingleChunkSummaryEnricher(
                chatClient,
                chatOptions,
                loggerFactory.CreateLogger<SingleChunkSummaryEnricher>()));
    }

    private static void ValidateRequest(DataIngestionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request.DocumentReader);
        ArgumentNullException.ThrowIfNull(request.Repository);

        if (!request.Repository.Exists)
        {
            throw new DirectoryNotFoundException(
                $"The repository '{request.Repository.FullName}' does not exist.");
        }

        if (string.IsNullOrWhiteSpace(request.SearchPattern))
        {
            throw new ArgumentException(
                "A search pattern is required.",
                nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.DocumentType))
        {
            throw new ArgumentException(
                "A document type is required.",
                nameof(request));
        }
    }
}
```

### 11.1 Durée de vie des objets

Le service est sans état, mais chaque appel crée :

- un tokenizer ;
- un chunker ;
- un writer ;
- un pipeline ;
- les processeurs nécessaires.

Seul le pipeline est déclaré avec `using`. Son implémentation de `Dispose()`
appelle elle-même `Dispose()` sur le writer reçu dans son constructeur. Le
pipeline possède donc le writer et les deux sont libérés avant le retour de
`IngestAsync`.

Ne pas déclarer également `PgVectorRagChunkWriter` avec `using` : à la sortie de
la méthode, le pipeline le libérerait une première fois, puis le `using` du
writer provoquerait un second appel à `Dispose()`.

Seul le rapport sort du service.

### 11.2 Logger factory

Le service utilise le `ILoggerFactory` du Generic Host. Il ne crée pas un second
logger factory avec :

```csharp
LoggerFactory.Create(...)
```

La configuration des logs reste centralisée.

## 12. Étape 8 — Configurer l'injection de dépendances

Ajouter dans `Infrastructure/DependencyInjection.cs` :

```csharp
using DotNetIALabs.Infrastructure.DataIngestion;
```

La section 5.3 ajoute la liaison et la validation de `DataIngestionOptions`.
Cette étape enregistre maintenant le service qui consomme ces options.

Enregistrer le nouveau service après les clients IA et le vector store :

```csharp
services.AddSingleton<IDataIngestionService, DataIngestionService>();
```

Le bloc final doit contenir conceptuellement les enregistrements suivants :

```csharp
services
    .AddOptions<AiOptions>()
    .Bind(configuration.GetSection(AiOptions.SectionName))
    .ValidateOnStart();

services
    .AddOptions<DataIngestionOptions>()
    .Bind(configuration.GetSection(DataIngestionOptions.SectionName))
    .ValidateOnStart();

services.AddSingleton<IValidateOptions<AiOptions>, AiOptionsValidator>();
services.AddSingleton<
    IValidateOptions<DataIngestionOptions>,
    DataIngestionOptionsValidator>();

services.AddSingleton<IChatClient>(CreateChatClient);

services.AddSingleton<
    IEmbeddingGenerator<string, Embedding<float>>>(
    CreateEmbeddingGenerator);

services.AddPostgresVectorStore(
    _ => vectorStoreConnectionString,
    serviceProvider => new PostgresVectorStoreOptions
    {
        EmbeddingGenerator = serviceProvider.GetRequiredService<
            IEmbeddingGenerator<string, Embedding<float>>>()
    });

services.AddSingleton<IDataIngestionService, DataIngestionService>();
services.AddSingleton<PdfDocumentReader>();
services.AddSingleton<RAGLabs>();
```

Le même singleton `IEmbeddingGenerator<string, Embedding<float>>` est utilisé à
deux endroits, avec deux responsabilités distinctes :

- `DataIngestionService` le transmet au `SemanticSimilarityChunker` ;
- `PostgresVectorStore` l'utilise automatiquement pour les upserts et les
  recherches effectuées avec du texte.

Cela ne crée pas deux clients Ollama et ne génère pas deux fois le vecteur du
record. Le chunker calcule les similarités nécessaires au découpage ; le vector
store génère ensuite le vecteur définitif stocké dans pgvector.

`DataIngestionService` peut être singleton, car il ne conserve pas de pipeline,
de writer ou de document entre deux appels.

`PgVectorRagChunkWriter` n'est pas enregistré dans DI : il contient des paramètres
propres à l'exécution (`DocumentType`, collection et dimensions) et il est créé
par le service.

## 13. Étape 9 — Simplifier `RAGLabs`

Le constructeur devient :

```csharp
using DotNetIALabs.Infrastructure;
using DotNetIALabs.Infrastructure.DataIngestion;
using Microsoft.Extensions.DataIngestion;

namespace DotNetIALabs.Presentation.Labs;

public sealed class RAGLabs(
    IDataIngestionService dataIngestionService,
    PdfDocumentReader pdfDocumentReader)
{
    // Méthodes ci-dessous.
}
```

Retirer du constructeur :

- `IChatClient` ;
- `IOptions<AiOptions>` ;
- `IEmbeddingGenerator<string, Embedding<float>>` ;
- `VectorStore`.

Supprimer également de `RAGLabs` :

- `CollectionName` ;
- la configuration du logger ;
- la configuration du chunker ;
- la construction du writer ;
- la construction du pipeline ;
- la classe imbriquée `SingleChunkSummaryEnricher` ;
- la boucle de recherche dépendant de `writer.VectorStoreCollection`.

### 13.1 Lab Markdown

```csharp
public async Task RunDataIngestionPipeline(
    CancellationToken cancellationToken)
{
    DirectoryInfo repository = FindDataDirectory(
        searchPattern: "*.md",
        documentType: "Markdown");

    DataIngestionRequest request = new(
        DocumentReader: new MarkdownReader(),
        Repository: repository,
        SearchPattern: "*.md",
        DocumentType: "Markdown",
        EnableImageAlternativeText: true,
        StopOnFirstError: true);

    DataIngestionReport report =
        await dataIngestionService.IngestAsync(
            request,
            cancellationToken);

    DisplayReport(report);
}
```

### 13.2 Lab PDF

```csharp
public async Task RunPdfDataIngestionPipeline(
    CancellationToken cancellationToken)
{
    DirectoryInfo repository = FindDataDirectory(
        searchPattern: "*.pdf",
        documentType: "PDF");

    DataIngestionRequest request = new(
        DocumentReader: pdfDocumentReader,
        Repository: repository,
        SearchPattern: "*.pdf",
        DocumentType: "PDF",
        EnableImageAlternativeText: false,
        StopOnFirstError: true);

    DataIngestionReport report =
        await dataIngestionService.IngestAsync(
            request,
            cancellationToken);

    DisplayReport(report);
}
```

L'enrichissement d'images reste désactivé pour le PDF actuel, car
`PdfDocumentReader` produit des paragraphes mais pas encore des éléments image.

### 13.3 Affichage du rapport

```csharp
private static void DisplayReport(DataIngestionReport report)
{
    Console.WriteLine(
        $"Collection : {report.CollectionName}\n" +
        $"Documents traités : {report.ProcessedCount}\n" +
        $"Réussites : {report.SucceededCount}\n" +
        $"Échecs : {report.FailedCount}");

    foreach (DocumentIngestionStatus document in report.Documents)
    {
        Console.WriteLine(
            $"- {document.DocumentId}: " +
            $"{(document.Succeeded ? "Succeeded" : "Failed")}");
    }
}
```

### 13.4 Localisation du dossier `Data`

Conserver la méthode `FindDataDirectory` dans `RAGLabs`. La recherche du dossier
est une préoccupation de présentation propre aux labs et non une responsabilité
du service générique d'ingestion.

## 14. Étape 10 — Compiler et corriger les namespaces

Exécuter :

```powershell
dotnet restore .\DotNetIALabs\DotNetIALabs.csproj
dotnet build .\DotNetIALabs\DotNetIALabs.csproj --no-restore
```

Points à contrôler :

- `IDataIngestionService` est une interface publique ;
- `DataIngestionRequest`, `DataIngestionReport` et
  `DocumentIngestionStatus` sont dans le bon namespace ;
- `RagChunkRecord` est dans `DotNetIALabs.Models` ;
- le writer est `internal` ;
- les anciens `using` de `RAGLabs` sont supprimés ;
- aucun package supplémentaire n'a été ajouté.

## 15. Étape 11 — Tester d'abord Markdown

Ordre recommandé :

1. laisser temporairement le lab PDF inchangé si nécessaire ;
2. migrer uniquement le lab Markdown ;
3. compiler ;
4. ingérer un seul fichier `.md` ;
5. inspecter PostgreSQL ;
6. vérifier que les embeddings ont été générés automatiquement et que les
   résumés sont présents ;
7. réexécuter le même lab ;
8. contrôler l'absence de doublons pour les mêmes positions de chunks ;
9. migrer ensuite le PDF.

Cette migration verticale réduit le nombre de causes possibles en cas d'erreur.

## 16. Étape 12 — Inspecter PostgreSQL

Lister les tables :

```sql
\dt
```

Inspecter la collection :

```sql
\d rag_chunks_v1
```

Si le provider utilise un quoting :

```sql
\d "rag_chunks_v1"
```

Lister les colonnes :

```sql
SELECT column_name, data_type, udt_name
FROM information_schema.columns
WHERE table_name = 'rag_chunks_v1'
ORDER BY ordinal_position;
```

Afficher quelques records :

```sql
SELECT *
FROM rag_chunks_v1
LIMIT 10;
```

Après avoir identifié le nom physique de la colonne vectorielle, contrôler sa
dimension avec la fonction pgvector :

```sql
SELECT vector_dims("<nom_colonne_vectorielle>")
FROM rag_chunks_v1
LIMIT 10;
```

La propriété .NET `EmbeddingSource` est une entrée de génération. Selon le
provider, sa valeur textuelle n'est pas restituée par `GetAsync`, même si la
colonne PostgreSQL contient bien le vecteur. Pour valider le fonctionnement côté
application, effectuer une recherche en passant directement une question
textuelle à `SearchAsync`.

Ne pas présumer les noms physiques des colonnes. Les inspecter avant d'écrire des
requêtes SQL dépendantes du provider.

## 17. Scénarios de validation

### 17.1 Configuration

- une collection vide dans `appsettings.json` bloque le démarrage ;
- un overlap négatif est rejeté ;
- un overlap supérieur ou égal à la taille du chunk est rejeté ;
- le validateur n'appelle aucun service externe.

### 17.2 Markdown

- un fichier `.md` produit un ou plusieurs `RagChunkRecord` ;
- `DocumentType` vaut `Markdown` ;
- `Content` contient le texte du chunk ;
- `Summary` est renseigné lorsque les résumés sont activés ;
- le writer ne contient aucun appel direct à `GenerateAsync` ;
- une recherche avec une question textuelle retrouve le chunk ;
- la colonne pgvector possède la dimension attendue.

### 17.3 PDF

- un PDF textuel est ingéré ;
- `DocumentType` vaut `PDF` ;
- un PDF sans couche texte conserve l'erreur explicite indiquant que l'OCR est
  nécessaire ;
- l'enrichissement d'images n'est pas activé tant que le reader ne produit pas
  d'images.

### 17.4 Réingestion

- réingérer le même document conserve les mêmes identifiants de chunks ;
- les chunks aux mêmes positions sont mis à jour ;
- le nombre de lignes ne doit pas doubler lorsque le nombre de chunks ne change
  pas ;
- la limite des chunks de fin obsolètes est connue et documentée.

### 17.5 Erreurs

- un dossier inexistant est rejeté avant la création du pipeline ;
- aucun fichier correspondant au motif produit une erreur claire ;
- `StopOnFirstError = true` interrompt au premier document en échec ;
- `OperationCanceledException` n'est pas absorbée ;
- le pipeline est libéré après une erreur et libère à son tour le writer ;
- le writer n'est pas déclaré dans un second `using`.

## 18. Annexes — évolutions après la version 1

Les sections suivantes ne font pas partie de l'implémentation du flux minimal.
Elles documentent les décisions à préserver afin d'enrichir progressivement le
lab sans réécrire son architecture.

### 18.1 Future recherche indépendante

La recherche ne doit pas être ajoutée dans `IDataIngestionService`.

Le futur service utilisera le même modèle et la même définition :

```csharp
VectorStoreCollectionDefinition definition =
    RagChunkCollectionDefinition.Create(embeddingDimensions);

VectorStoreCollection<string, RagChunkRecord> collection =
    vectorStore.GetCollection<string, RagChunkRecord>(
        collectionName,
        definition);
```

Puis :

```csharp
await foreach (VectorSearchResult<RagChunkRecord> result in
    collection.SearchAsync(
        question,
        top: 3,
        cancellationToken: cancellationToken))
{
    Console.WriteLine(result.Record.Content);
}
```

`question` est une chaîne de caractères. Le vector store génère automatiquement
son embedding avec le même générateur que celui utilisé lors de l'ingestion.

Le test architectural décisif sera :

1. ingérer les documents ;
2. arrêter complètement l'application ;
3. redémarrer ;
4. lancer uniquement la recherche ;
5. retrouver les chunks sans réingestion.

### 18.2 Future ingestion incrémentale complète

La première version utilise des identifiants déterministes. Pour obtenir un vrai
remplacement atomique des chunks d'un document, ajouter ensuite l'une des
stratégies suivantes.

#### Option A — Manifeste de document

Conserver pour chaque document la liste de ses identifiants de chunks :

```text
DocumentId -> [ChunkId1, ChunkId2, ...]
```

Lors d'une réingestion :

1. charger l'ancien manifeste ;
2. produire les nouvelles clés ;
3. calculer les clés obsolètes ;
4. supprimer les clés obsolètes ;
5. upserter les nouveaux chunks ;
6. mettre à jour le manifeste.

#### Option B — Suppression par `DocumentId`

Si une version future du provider permet une suppression filtrée fiable :

1. supprimer tous les records du document ;
2. insérer la nouvelle série de chunks ;
3. exécuter l'opération dans une transaction lorsque le provider le permet.

Ne pas présenter la première version comme totalement incrémentale tant que ce
nettoyage n'est pas implémenté.

### 18.3 Versionnement du schéma

Créer une nouvelle collection en cas de changement de :

- dimension d'embedding ;
- modèle d'embedding incompatible ;
- type de clé ;
- propriétés obligatoires ;
- fonction de distance ;
- structure du modèle.

Exemple :

```text
rag_chunks_v1
rag_chunks_v2
```

Une nouvelle version implique une réingestion complète des documents.

### 18.4 Enrichissement progressif du modèle

L'évolution recommandée est la suivante :

| Version | Ajouts principaux | Objectif |
|---|---|---|
| V1 | modèle minimal décrit dans ce document | ingestion typée opérationnelle |
| V2 | `StartPageNumber`, `EndPageNumber`, `Section` | citations et traçabilité |
| V3 | hash du contenu, date de modification, statut d'ingestion | ingestion incrémentale fiable |
| V4 | métadonnées GED, OCR, confiance, type de contenu | PDF scannés et usages professionnels |

Pour la V2, il ne suffira pas d'ajouter des propriétés à `RagChunkRecord`. La
provenance devra être transportée sur tout le flux :

```text
DocumentReader -> document/sections -> chunker/métadonnées -> writer -> record
```

Un chunk pouvant couvrir plusieurs pages, préférer `StartPageNumber` et
`EndPageNumber` à un unique `PageNumber`. Lors d'un changement de schéma,
créer `rag_chunks_v2` et réingérer les documents ; le contrat
`IDataIngestionService` et les appels des labs pourront rester inchangés.

## 19. Ordre global d'implémentation

```text
1. Aligner DataIngestionOptions sur la collection rag_chunks_v1
2. Lier et valider DataIngestionOptions dans AddInfrastructure
3. Vérifier l'injection et l'utilisation de IOptions dans le service
4. Créer RagChunkRecord
5. Créer RagChunkCollectionDefinition
6. Valider l'upsert automatique, la relecture et la recherche textuelle
7. Créer PgVectorRagChunkWriter
8. Tester le writer sur un document Markdown
9. Extraire SingleChunkSummaryEnricher
10. Corriger DataIngestionRequest et DataIngestionReport
11. Transformer IDataIngestionService en interface
12. Implémenter DataIngestionService
13. Enregistrer le service dans l'injection de dépendances
14. Migrer le lab Markdown
15. Compiler et tester Markdown
16. Migrer le lab PDF
17. Tester PDF
18. Inspecter la table pgvector
19. Tester une seconde ingestion
20. Arrêter la version 1 et effectuer un bilan
```

`IVectorSearchService`, le nettoyage complet des chunks obsolètes, la
provenance des pages et le RAG complet sont des étapes ultérieures. Ils ne
doivent pas être ajoutés pour considérer cette version terminée.

## 20. Critères de fin

L'implémentation est terminée lorsque :

- la section `DataIngestion` est liée à `DataIngestionOptions` et validée au
  démarrage ;
- `DataIngestionService` reçoit les options par `IOptions<T>` et les labs ne les
  consomment pas directement ;
- les deux labs injectent `IDataIngestionService` ;
- le pipeline n'est plus configuré dans `RAGLabs` ;
- les chunks sont stockés sous forme de `RagChunkRecord` ;
- `EmbeddingSource` est une propriété vectorielle de type `string` ;
- le générateur d'embeddings est configuré sur `PostgresVectorStore` ;
- `PgVectorRagChunkWriter` n'appelle pas directement `GenerateAsync` ;
- les records sont upsertés par lot afin de permettre une génération groupée ;
- la dimension du vecteur vient du fournisseur actif ;
- la collection possède un nom versionné ;
- le writer dynamique n'est plus utilisé dans ces deux labs ;
- le service retourne uniquement `DataIngestionReport` ;
- les ressources sont libérées dans le service ;
- Markdown et PDF écrivent dans le même schéma ;
- la réingestion aux mêmes positions effectue des upserts ;
- la limite concernant les chunks obsolètes est connue ;
- les annulations sont propagées ;
- le projet compile sans avertissement ajouté ;
- les autres labs restent fonctionnels.

## 21. Charge indicative

| Activité | Estimation |
|---|---:|
| Alignement, injection et utilisation des options | 0,5 à 1 h |
| Modèle et définition de collection | 1 à 2 h |
| Jalon d'upsert, de relecture et de recherche textuelle | 1 à 2 h |
| Writer typé pgvector avec génération automatique | 2 à 4 h |
| Contrats et service d'ingestion | 3 à 4 h |
| Migration Markdown | 1 à 2 h |
| Migration PDF | 1 à 2 h |
| DI, compilation et nettoyage | 1 à 2 h |
| Tests PostgreSQL/Ollama et corrections | 2 à 4 h |
| **Total première version** | **12,5 à 23 h** |

Le nettoyage complet des chunks obsolètes représente ensuite environ une demi à
une journée supplémentaire selon la stratégie retenue.
