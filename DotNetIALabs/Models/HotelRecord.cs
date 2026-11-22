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
        VectorDimensions,
        DistanceFunction = DistanceFunction.CosineDistance,
        IndexKind = IndexKind.Hnsw)]
    public ReadOnlyMemory<float>? DescriptionEmbedding { get; set; }
}
