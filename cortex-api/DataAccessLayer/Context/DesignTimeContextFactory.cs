using System.Text.Json;
using System.Xml.Linq;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EstateHub.DataAccess.Context;


public class DesignTimeContextFactory : IDesignTimeDbContextFactory<EstateHubContext>
{
    private const string Key = "ConnectionStrings:Default";

    public EstateHubContext CreateDbContext(string[] args)
    {
        var connection =
            Environment.GetEnvironmentVariable("ESTATEHUB_CONNECTION")
            ?? FromUserSecrets()
            ?? FromApiSettings()
            ?? throw new InvalidOperationException(
                "No connection string. Set ESTATEHUB_CONNECTION, or store one with: "
                + $"dotnet user-secrets set \"{Key}\" \"<connection string>\" "
                + "--project EstateHub_Backend");

        var options = new DbContextOptionsBuilder<EstateHubContext>()
            .UseSqlServer(connection)
            .Options;

        return new EstateHubContext(options);
    }

    /// <summary>
    /// The developer's secret store, which is where the password belongs and
    /// where the API reads it from in development. The store is keyed by the
    /// backend's UserSecretsId, so that is read from its csproj rather than
    /// repeated here — two copies of an id is one copy too many.
    /// </summary>
    private static string? FromUserSecrets()
    {
        var csproj = Find("EstateHub_Backend", "EstateHub_Backend.csproj");
        if (csproj is null)
        {
            return null;
        }

        string? id;
        try
        {
            id = XDocument.Load(csproj).Descendants("UserSecretsId").FirstOrDefault()?.Value;
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        var store = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft",
            "UserSecrets",
            id,
            "secrets.json");

        // user-secrets writes the flat "ConnectionStrings:Default" form.
        return Read(store, root =>
            root.TryGetProperty(Key, out var flat) ? flat.GetString() : null);
    }

    /// <summary>
    /// The API's appsettings.json — the fallback for a checkout with no secrets
    /// set, and the file that names the server for everyone.
    /// </summary>
    private static string? FromApiSettings()
    {
        var file = Find("EstateHub_Backend", "appsettings.json");

        return file is null
            ? null
            : Read(file, root =>
                root.TryGetProperty("ConnectionStrings", out var strings)
                && strings.TryGetProperty("Default", out var value)
                    ? value.GetString()
                    : null);
    }

    /// <summary>
    /// Walks up from wherever <c>dotnet ef</c> was started looking for a file,
    /// so the commands work from the solution root or from either project.
    /// </summary>
    private static string? Find(params string[] parts)
    {
        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
             dir is not null;
             dir = dir.Parent)
        {
            var candidate = Path.Combine([dir.FullName, .. parts]);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>
    /// Pulls one value out of a JSON file. A missing or malformed file is not
    /// an error here — the caller moves on to the next place to look, and only
    /// runs out of places once, with a message that says what to do.
    /// </summary>
    private static string? Read(string path, Func<JsonElement, string?> pick)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var value = pick(doc.RootElement);
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }
}
