using System.Text.Json.Serialization;
using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.Notifications;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.State;
using ImmichWindowsWallpaper.Core.Updates;

namespace ImmichWindowsWallpaper.Core;

/// <summary>Serializacja JSON generowana w czasie kompilacji (szybki start, bez refleksji).</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    AllowTrailingCommas = true,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(AppState))]
[JsonSerializable(typeof(AlertState))]
[JsonSerializable(typeof(UpdateState))]
[JsonSerializable(typeof(CacheIndex))]
[JsonSerializable(typeof(NetworkMemoryFile))]
internal sealed partial class CoreJsonContext : JsonSerializerContext;
