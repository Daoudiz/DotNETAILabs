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
