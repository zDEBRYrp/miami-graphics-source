using System;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace MiamiGraphics.Shell.Bridge;

// A web companion is local-only and each launch gets a fresh session secret.
internal sealed class LocalWebSession
{
    private readonly byte[] _secret = RandomNumberGenerator.GetBytes(32);
    internal string Token => Convert.ToHexString(_secret).ToLowerInvariant();
    internal int Port { get; }
    internal LocalWebSession(int port)
    {
        if (port < 1 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        Port = port;
    }
    internal bool IsAuthorized(IPAddress? remote, string? origin, string? token)
    {
        if (remote == null || !IPAddress.IsLoopback(remote) ||
            !Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttp || uri.Host != "127.0.0.1" || uri.Port != Port ||
            uri.AbsolutePath != "/" || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return false;
        if (token == null || token.Length != 64) return false;
        try { return CryptographicOperations.FixedTimeEquals(_secret, Convert.FromHexString(token)); }
        catch (FormatException) { return false; }
    }
}
