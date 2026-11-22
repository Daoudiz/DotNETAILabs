using Microsoft.Extensions.Options;

namespace DotNetIALabs.Configuration;

public sealed class DataIngestionOptionsValidator
    : IValidateOptions<DataIngestionOptions>
{
    public ValidateOptionsResult Validate(
        string? name,
        DataIngestionOptions options)
    {
        List<string> errors = [];

        if (string.IsNullOrWhiteSpace(options.CollectionName))
        {
            errors.Add("DataIngestion:CollectionName est obligatoire.");
        }

        if (string.IsNullOrWhiteSpace(options.TokenizerEncoding))
        {
            errors.Add("DataIngestion:TokenizerEncoding est obligatoire.");
        }

        if (options.MaxTokensPerChunk <= 0)
        {
            errors.Add("DataIngestion:MaxTokensPerChunk doit être supérieur à 0.");
        }

        if (options.OverlapTokens < 0)
        {
            errors.Add("DataIngestion:OverlapTokens ne peut pas être négatif.");
        }

        if (options.OverlapTokens >= options.MaxTokensPerChunk)
        {
            errors.Add(
                "DataIngestion:OverlapTokens doit être inférieur à " +
                "MaxTokensPerChunk.");
        }

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors);
    }
}
