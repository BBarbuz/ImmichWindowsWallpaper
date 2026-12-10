using System.Net;

namespace ImmichWindowsWallpaper.Core.Immich;

/// <summary>CON-4: rodzaj problemu, z którego UI buduje komunikat „co poprawić”.</summary>
public enum ImmichErrorKind
{
    /// <summary>Adres ma zły format.</summary>
    InvalidAddress,

    /// <summary>Serwer nie odpowiada (brak sieci, zła nazwa, port zamknięty, przekroczony czas).</summary>
    Unreachable,

    /// <summary>Pod adresem odpowiada coś, co nie jest serwerem Immich.</summary>
    NotImmich,

    /// <summary>CON-6: certyfikat nie jest zaufany i nie został zaakceptowany (TOFU).</summary>
    CertificateUntrusted,

    /// <summary>CON-6: certyfikat różni się od zaakceptowanego wcześniej dla tego adresu.</summary>
    CertificateChanged,

    /// <summary>Zły e-mail lub hasło.</summary>
    InvalidCredentials,

    /// <summary>Klucz API nieprawidłowy albo usunięty.</summary>
    InvalidApiKey,

    /// <summary>CON-3: kluczowi brakuje uprawnienia.</summary>
    MissingPermission,

    /// <summary>CON-5: wersja Immich starsza niż wspierana.</summary>
    UnsupportedVersion,

    /// <summary>Nie znaleziono (np. album usunięty albo już nieudostępniony, podgląd jeszcze niewygenerowany).</summary>
    NotFound,

    /// <summary>Błąd po stronie serwera (5xx) albo przeciążenie (429).</summary>
    ServerError,

    /// <summary>Nieoczekiwana odpowiedź.</summary>
    UnexpectedResponse,
}

/// <summary>Błąd komunikacji z Immich. Komunikat nigdy nie zawiera klucza API, hasła ani tokenu.</summary>
public sealed class ImmichException : Exception
{
    public ImmichException()
    {
    }

    public ImmichException(string message)
        : base(message)
    {
    }

    public ImmichException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ImmichException(ImmichErrorKind kind, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
    }

    public ImmichErrorKind Kind { get; init; } = ImmichErrorKind.UnexpectedResponse;

    public HttpStatusCode? StatusCode { get; init; }

    /// <summary>CON-4: brakujące uprawnienia klucza.</summary>
    public IReadOnlyList<string> MissingPermissions { get; init; } = [];

    /// <summary>CON-6: certyfikat do pokazania użytkownikowi.</summary>
    public ServerCertificateInfo? Certificate { get; init; }

    /// <summary>CON-5: wersja serwera, gdy jest nieobsługiwana.</summary>
    public ImmichServerVersion? ServerVersion { get; init; }

    /// <summary>Warto ponowić później: chwilowy brak sieci, przeciążenie, błąd serwera.</summary>
    public bool IsTransient => Kind is ImmichErrorKind.Unreachable or ImmichErrorKind.ServerError;
}
