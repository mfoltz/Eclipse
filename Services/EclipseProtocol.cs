using System;
using System.Security.Cryptography;
using System.Text;

namespace Eclipse.Services;

internal enum NetworkEventSubType
{
    RegisterUser = 0,
    ProgressToClient = 1,
    ConfigsToClient = 2
}

internal static class EclipseProtocol
{
    // Bloodcraft expects three numeric components and selects its handler by major.minor.
    // Change this only when the wire format changes.
    internal const string Version = "1.3.0";

    internal static string CreateRegistration(ulong platformId, byte[] key)
    {
        string message = $"[ECLIPSE][{(int)NetworkEventSubType.RegisterUser}]:{Version};{platformId}";
        using var hmac = new HMACSHA256(key);
        string mac = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(message)));
        return $"{message};mac{mac}";
    }
}
