using System.Text.Json.Serialization;

namespace ImmichWindowsWallpaper.Core.Immich;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    NumberHandling = JsonNumberHandling.AllowReadingFromString)]
[JsonSerializable(typeof(LoginRequestDto))]
[JsonSerializable(typeof(LoginResponseDto))]
[JsonSerializable(typeof(ApiKeyCreateDto))]
[JsonSerializable(typeof(ApiKeyCreateResponseDto))]
[JsonSerializable(typeof(ApiKeyResponseDto))]
[JsonSerializable(typeof(ServerPingResponseDto))]
[JsonSerializable(typeof(ServerVersionResponseDto))]
[JsonSerializable(typeof(IReadOnlyList<AlbumDto>))]
[JsonSerializable(typeof(IReadOnlyList<TimeBucketDto>))]
[JsonSerializable(typeof(TimeBucketAssetsDto))]
[JsonSerializable(typeof(ErrorResponseDto))]
internal sealed partial class ImmichJsonContext : JsonSerializerContext;
