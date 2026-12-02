using Npgsql;

namespace Expenn.Api.Configuration;

/// <summary>
/// Maps the workspace-wide environment names from .env.example onto ASP.NET
/// configuration keys, so .env, .env.prod and Compose use one name per value.
/// Set values win over appsettings.json; empty ones are ignored.
/// </summary>
public static class EnvironmentAliases
{
    private static readonly (string Variable, string Key)[] Aliases =
    [
        ("AUTH_SECRET", "Jwt:Secret"),
        ("APP_URL", "Cors:AllowedOrigins:0"),
        ("MINIO_ENDPOINT", "Storage:Endpoint"),
        ("MINIO_PUBLIC_URL", "Storage:PublicUrl"),
        ("MINIO_BUCKET", "Storage:Bucket"),
        ("MINIO_ACCESS_KEY", "Storage:AccessKey"),
        ("MINIO_SECRET_KEY", "Storage:SecretKey"),
        ("RESEND_API_KEY", "Email:ResendApiKey"),
        ("EMAIL_FROM", "Email:From"),
        ("ORS_API_KEY", "OpenRouteService:ApiKey"),
    ];

    public static void AddEnvironmentAliases(this ConfigurationManager configuration)
    {
        var values = new Dictionary<string, string?>();
        foreach (var (variable, key) in Aliases)
        {
            var value = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrWhiteSpace(value)) values[key] = value;
        }

        var databaseUrl = Environment.GetEnvironmentVariable("DATABASE_URL");
        if (!string.IsNullOrWhiteSpace(databaseUrl))
            values["ConnectionStrings:DefaultConnection"] = ToNpgsqlConnectionString(databaseUrl);

        configuration.AddInMemoryCollection(values);
    }

    /// <summary>
    /// Converts postgresql://user:password@host:port/database?sslmode=require into
    /// Npgsql's keyword form. Anything else is returned unchanged.
    /// </summary>
    public static string ToNpgsqlConnectionString(string databaseUrl)
    {
        if (!Uri.TryCreate(databaseUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("postgres" or "postgresql"))
            return databaseUrl;

        var credentials = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
            Username = Uri.UnescapeDataString(credentials[0]),
        };
        if (credentials.Length > 1) builder.Password = Uri.UnescapeDataString(credentials[1]);

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            builder[Uri.UnescapeDataString(parts[0])] = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty;
        }
        return builder.ConnectionString;
    }
}
