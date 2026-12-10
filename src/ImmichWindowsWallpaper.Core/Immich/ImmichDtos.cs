using System.Text.Json;

namespace ImmichWindowsWallpaper.Core.Immich;

// Modele JSON tylko dla pól, których aplikacja potrzebuje. Nazwy i kształty sprawdzone w specyfikacji OpenAPI
// Immich v2.4.1 i v3.4.2 (immich-app/immich, open-api/immich-openapi-specs.json). Nieznane pola są pomijane.

internal sealed record LoginRequestDto(string Email, string Password);

internal sealed record LoginResponseDto
{
    public string? AccessToken { get; init; }

    public string? UserId { get; init; }

    public string? Name { get; init; }
}

internal sealed record ApiKeyCreateDto(string Name, IReadOnlyList<string> Permissions);

internal sealed record ApiKeyCreateResponseDto
{
    public string? Secret { get; init; }
}

internal sealed record ApiKeyResponseDto
{
    public string? Name { get; init; }

    public IReadOnlyList<string>? Permissions { get; init; }
}

internal sealed record ServerPingResponseDto
{
    public string? Res { get; init; }
}

/// <summary>v3 dodaje <c>prerelease</c> i <c>featureLevel</c>; v2 ich nie ma.</summary>
internal sealed record ServerVersionResponseDto
{
    public int Major { get; init; }

    public int Minor { get; init; }

    public int Patch { get; init; }
}

internal sealed record UserDto
{
    public string? Id { get; init; }

    public string? Name { get; init; }
}

internal sealed record AlbumUserDto
{
    public UserDto? User { get; init; }
}

/// <summary>v2: <c>owner</c> i <c>ownerId</c>; v3: właściciel jest pierwszym wpisem <c>albumUsers</c>.</summary>
internal sealed record AlbumDto
{
    public string? Id { get; init; }

    public string? AlbumName { get; init; }

    public int AssetCount { get; init; }

    public bool Shared { get; init; }

    public UserDto? Owner { get; init; }

    public IReadOnlyList<AlbumUserDto>? AlbumUsers { get; init; }

    public string? AlbumThumbnailAssetId { get; init; }
}

internal sealed record TimeBucketDto
{
    public string? TimeBucket { get; init; }

    public int Count { get; init; }
}

/// <summary>Odpowiedź kolumnowa: i-ty element każdej tablicy opisuje i-te zdjęcie.</summary>
internal sealed record TimeBucketAssetsDto
{
    public IReadOnlyList<string?>? Id { get; init; }

    public IReadOnlyList<bool?>? IsImage { get; init; }

    public IReadOnlyList<bool?>? IsTrashed { get; init; }

    public IReadOnlyList<string?>? Visibility { get; init; }
}

/// <summary>Błąd: w v2 <c>message</c> bywa tablicą tekstów (walidacja), w v3 jest tekstem.</summary>
internal sealed record ErrorResponseDto
{
    public JsonElement Message { get; init; }
}
