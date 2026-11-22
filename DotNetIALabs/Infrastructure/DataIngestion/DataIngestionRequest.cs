using Microsoft.Extensions.DataIngestion;
using System;
using System.Collections.Generic;
using System.Text;

namespace DotNetIALabs.Infrastructure.DataIngestion
{
    public sealed record DataIngestionRequest (        
        IngestionDocumentReader DocumentReader,
        DirectoryInfo Repository,
        string SearchPattern,
        string DocumentType,
        bool EnableImageAlternativeText = false,
        bool StopOnFirstError = true);
}

public sealed record DocumentIngestionStatus(
    string DocumentId,
    bool Succeeded);

public sealed class DataIngestionReport
{
    public required string CollectionName { get; init; }
    public required IReadOnlyList<DocumentIngestionStatus> Documents { get; init; }

    public int ProcessedCount => Documents.Count;
    public int SucceededCount => Documents.Count(document => document.Succeeded);
    public int FailedCount => Documents.Count(document => !document.Succeeded);
    public bool Succeeded => ProcessedCount > 0 && FailedCount == 0;
}