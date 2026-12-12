$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot/../.."
$protocol = Get-Content "$root/Services/EclipseProtocol.cs" -Raw
$patch = Get-Content "$root/Patches/ClientChatSystemPatch.cs" -Raw

# Compile the production encoder without the game or generated plugin metadata.
Add-Type -TypeDefinition ($protocol + @"

public static class RegistrationFixture
{
    public static string Encode(ulong id, byte[] key) => EclipseProtocol.CreateRegistration(id, key);
}
"@)

$key = [byte[]](1..32)
$body = '[ECLIPSE][0]:1.3.0;76561198000000000'
$mac = [Security.Cryptography.HMACSHA256]::HashData($key, [Text.Encoding]::UTF8.GetBytes($body))
$expected = $body + ';mac' + [Convert]::ToBase64String($mac)
if ([Eclipse.Services.RegistrationFixture]::Encode(76561198000000000, $key) -cne $expected) {
    throw 'Bloodcraft 1.3 registration format or signature changed'
}

# Exercise the wiring guard as well. Logging can still use the plugin version.
$start = $patch.IndexOf('else if (!_userRegistered')
$end = $patch.IndexOf('internal static bool TryHandleBridgeServerMessage')
if ($start -lt 0 -or $end -le $start) { throw 'Registration path moved. Review this test.' }
$send = $patch.Substring($start, $end - $start)
if ($send -match 'PLUGIN_VERSION|\bVERSION\b|modVersion' -or
    $send -notmatch 'SendRegistration\(EclipseProtocol\.CreateRegistration\(') {
    throw 'Registration must send the signed protocol message independently of the plugin version'
}
'PASS signed 1.3.0 registration and plugin-independent send path'
