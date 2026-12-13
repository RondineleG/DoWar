using System.Text.Json;
using System.Text.Json.Serialization;
using DoWar.Game.Contracts;

namespace DoWar.Core;

public static class OrlaMap
{
    public static MapDefinition Definition { get; } = Load();

    private static MapDefinition Load()
    {
        using var stream = typeof(OrlaMap).Assembly.GetManifestResourceStream("DoWar.Core.Maps.Orla.json")
            ?? throw new InvalidOperationException("Mapa de Orla não encontrado.");
        return JsonSerializer.Deserialize(stream, MapJsonContext.Default.MapDefinition)
            ?? throw new InvalidOperationException("Mapa de Orla inválido.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(MapDefinition))]
internal partial class MapJsonContext : JsonSerializerContext;
