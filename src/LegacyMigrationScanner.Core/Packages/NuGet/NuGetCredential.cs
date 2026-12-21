using System.Net.Http.Headers;
using System.Text;

namespace LegacyMigrationScanner.Core.Packages.NuGet;

/// <summary>
/// Basic-auth credential for a private feed (Azure Artifacts, GitHub Packages, ProGet, ... accept a PAT as password).
/// <see cref="ToString"/> never reveals the password, so the value is safe in logs and exception messages.
/// </summary>
public sealed class NuGetCredential
{
    public NuGetCredential(string username, string password)
    {
        ArgumentNullException.ThrowIfNull(username);
        ArgumentException.ThrowIfNullOrEmpty(password);
        Username = username;
        Password = password;
    }

    public string Username { get; }

    public string Password { get; }

    internal AuthenticationHeaderValue ToHeader() =>
        new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(Username + ":" + Password)));

    public override string ToString() => $"{Username}:***";
}
