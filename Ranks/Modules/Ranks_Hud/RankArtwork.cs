namespace RanksHud;

internal static class RankArtwork
{
    private static readonly (string Key, string Name)[] Competitive = [
        ("Silver I","Серебро I"), ("Silver II","Серебро II"), ("Silver III","Серебро III"),
        ("Silver IV","Серебро IV"), ("Silver Elite","Серебро — Элита"),
        ("Silver Elite Master","Великий магистр серебра"), ("Gold Nova I","Золотая звезда I"),
        ("Gold Nova II","Золотая звезда II"), ("Gold Nova III","Золотая звезда III"),
        ("Gold Nova Master","Золотая звезда — Магистр"), ("Master Guardian I","Магистр-хранитель I"),
        ("Master Guardian II","Магистр-хранитель II"), ("Master Guardian Elite","Магистр-хранитель — Элита"),
        ("BigStar","Заслуженный магистр-хранитель"), ("Legendary Eagle","Легендарный беркут"),
        ("Legendary Eagle Master","Легендарный беркут — Магистр"), ("Supreme","Великий магистр высшего ранга"),
        ("The Global Elite","Всемирная элита")
    ];
    private static readonly Dictionary<string, (string Name, string Icon)> Artwork = Build();
    private static Dictionary<string, (string Name, string Icon)> Build()
    {
        var result = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < Competitive.Length; i++)
        {
            var rank = Competitive[i];
            var entry = (rank.Name, "competitive" + (i + 1));
            result[rank.Key] = entry;
            result[rank.Name] = entry;
        }
        result["Distinguished Master Guardian"] = result["BigStar"];
        result["Supreme Master First Class"] = result["Supreme"];
        result["Global Elite"] = result["The Global Elite"];
        result["None"] = ("Без звания", "");
        return result;
    }
    public static (string Name, string Icon) Resolve(string name) =>
        Artwork.TryGetValue(name, out var known) ? known : (name, "");
}
