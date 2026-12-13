using System.Text.Json;
using System.Text.Json.Serialization;
using DoWar.Game.Contracts;

namespace DoWar.Core;

public static class GameMaps
{
    private static readonly Lazy<MapDefinition> Orla = new(() => Load("Orla"));
    private static readonly Lazy<MapDefinition> Brazil = new(() => Load("Brasil"));

    public static MapDefinition Get(GameScenario scenario) => scenario switch
    {
        GameScenario.Orla => Orla.Value,
        GameScenario.Brazil => Brazil.Value,
        _ => throw new ArgumentOutOfRangeException(nameof(scenario))
    };

    private static MapDefinition Load(string name)
    {
        using var stream = typeof(GameMaps).Assembly.GetManifestResourceStream($"DoWar.Core.Maps.{name}.json")
            ?? throw new InvalidOperationException($"Mapa {name} não encontrado.");
        return JsonSerializer.Deserialize(stream, MapJsonContext.Default.MapDefinition)
            ?? throw new InvalidOperationException($"Mapa {name} inválido.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(MapDefinition))]
internal partial class MapJsonContext : JsonSerializerContext;
