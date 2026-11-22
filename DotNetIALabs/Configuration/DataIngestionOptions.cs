using System;
using System.Collections.Generic;
using System.Text;

namespace DotNetIALabs.Configuration
{
    public sealed class DataIngestionOptions
    {
        public const string SectionName = "DataIngestion";

        public string CollectionName { get; init; } = "data-with-summary-v1";
        public string TokenizerEncoding { get; init; } = "o200k_base";
        public int MaxTokensPerChunk { get; init; } = 400;
        public int OverlapTokens { get; init; }
        public bool EnableSummaries { get; init; } = true;
        public bool IncrementalIngestion { get; init; } = true;
    }
}
