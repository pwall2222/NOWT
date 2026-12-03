using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using RestSharp;
using NOWT.Objects;

namespace NOWT.Helpers;

public static class Login
{
    public static async Task<bool> LocalLoginAsync()
    {
        await GetLatestVersionAsync().ConfigureAwait(false);
        var options = new RestClientOptions(
            $"https://127.0.0.1:{Constants.Port}/entitlements/v1/token"
        )
        {
            RemoteCertificateValidationCallback = (sender, certificate, chain, sslPolicyErrors) =>
                true
        };
        var client = new RestClient(options);
        var request = new RestRequest().AddHeader(
            "Authorization",
            $"Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes($"riot:{Constants.LPassword}"))}"
        );
        var response = await client
            .ExecuteGetAsync<EntitlementsResponse>(request)
            .ConfigureAwait(false);
        if (!response.IsSuccessful)
        {
            Constants.Log.Error("LocalLoginAsync Failed");
            return false;
        }

        Constants.AccessToken = response.Data.AccessToken;
        Constants.EntitlementToken = response.Data.Token;
        Constants.Ppuuid = response.Data.Subject;
        Constants.Log.Information("Logged in as {Ppuuid}", Constants.Ppuuid);
        return true;
    }

    public static async Task LocalRegionAsync()
    {
        var options = new RestClientOptions(
            new Uri($"https://127.0.0.1:{Constants.Port}/product-session/v1/external-sessions")
        )
        {
            RemoteCertificateValidationCallback = (sender, certificate, chain, sslPolicyErrors) =>
                true
        };

        var client = new RestClient(options);
        var request = new RestRequest()
            .AddHeader(
                "Authorization",
                $"Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes($"riot:{Constants.LPassword}"))}"
            )
            .AddHeader("X-Riot-ClientPlatform", Constants.Platform)
            .AddHeader("X-Riot-ClientVersion", Constants.Version);
        var response = await client
            .ExecuteGetAsync<ExternalSessionsResponse>(request)
            .ConfigureAwait(false);
        if (!response.IsSuccessful || response.Content == "{}")
        {
            Constants.Log.Error("LocalRegionAsync Failed: {e}", response.ErrorException);
            return;
        }

        foreach (
            var parts in from session in response.Data.ExtensionData
            select session.Value.Deserialize<ExternalSessions>() into game
            where game is { ProductId: "valorant" }
            select game.LaunchConfiguration.Arguments[4].Split('=', '&')
        )
        {
            switch (parts[1])
            {
                case "latam":
                    Constants.Region = "na";
                    Constants.Shard = "latam";
                    break;
                case "br":
                    Constants.Region = "na";
                    Constants.Shard = "br";
                    break;
                default:
                    Constants.Region = parts[1];
                    Constants.Shard = parts[1];
                    break;
            }

            break;
        }
    }

    public static void AddAuthToRequest(RestRequest request)
    {
        request.AddHeader("X-Riot-Entitlements-JWT", Constants.EntitlementToken);
        request.AddHeader("Authorization", $"Bearer {Constants.AccessToken}");
        request.AddHeader("X-Riot-ClientPlatform", Constants.Platform);
        request.AddHeader("X-Riot-ClientVersion", Constants.Version);
    }

    public static async Task<string[]> GetNameServiceGetUsernamesAsync(Guid[] puuids)
    {
        if (puuids.Length == 0)
            return null;
        var options = new RestClientOptions(
            new Uri($"https://pd.{Constants.Region}.a.pvp.net/name-service/v2/players")
        )
        {
            RemoteCertificateValidationCallback = (sender, certificate, chain, sslPolicyErrors) =>
                true
        };
        var client = new RestClient(options);
        RestRequest request = new() { RequestFormat = DataFormat.Json };

        AddAuthToRequest(request);

        string[] body = new string[puuids.Length];
        for (int i = 0; i < puuids.Length; i++)
        {
            body[i] = puuids[i].ToString();
        }

        request.AddJsonBody(body);
        var response = await client.ExecutePutAsync(request).ConfigureAwait(false);
        string[] names = new string[puuids.Length];
        if (response.IsSuccessful)
            try
            {
                var incorrectContent = response.Content.Replace("\n", string.Empty);
                var content = JsonSerializer.Deserialize<NameServiceResponse[]>(incorrectContent);
                for (int i = 0; i < puuids.Length; i++)
                {
                    names[i] = content[i].GameName + "#" + content[i].TagLine;
                }
                return names;
            }
            catch (Exception e)
            {
                Constants.Log.Error("GetNameServiceGetUsernameAsync Failed: {e}", e);
                return new string[] { "" };
            }

        Constants.Log.Error("GetNameServiceGetUsernameAsync Failed: {e}", response.ErrorException);
        return new string[] { "" };
    }

    public static async Task<string> GetNameServiceGetUsernameAsync(Guid puuid)
    {
        if (puuid == Guid.Empty)
            return null;
        string[] names = await GetNameServiceGetUsernamesAsync(new Guid[1] { puuid });
        return names[0];
    }

    private static async Task GetLatestVersionAsync()
    {
        var version = await GetClientVersionFromGameLogAsync().ConfigureAwait(false);
        if (string.IsNullOrEmpty(version))
        {
            var lines = await File.ReadAllLinesAsync(
                    Constants.LocalAppDataPath + "\\ValAPI\\version.json"
                )
                .ConfigureAwait(false);
            version = lines[0];
        }

        Constants.Version = version;
        Constants.Log.Information("Using client version {Version}", version);
    }

    // The game writes its exact client version to ShooterGame.log. valorant-api.com can be a patch
    // behind, and Riot answers some requests (content-service among them) with 404 when the
    // X-Riot-ClientVersion header is stale, which left every player shown as unrated.
    private static async Task<string> GetClientVersionFromGameLogAsync()
    {
        const string marker = "CI server version:";
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VALORANT",
            "Saved",
            "Logs",
            "ShooterGame.log"
        );
        if (!File.Exists(path))
            return null;

        try
        {
            // The game keeps the log open for writing, so share it.
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );
            using var reader = new StreamReader(stream);
            string line;
            while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
            {
                var index = line.IndexOf(marker, StringComparison.Ordinal);
                if (index < 0)
                    continue;

                var version = line[(index + marker.Length)..].Trim();
                var parts = version.Split('-');
                // Older builds logged "release-08.11-12-2371313"; the header wants
                // "release-08.11-shipping-12-2371313". Current builds already include it.
                if (parts.Length == 4 && parts[2] != "shipping")
                    version = string.Join('-', parts[0], parts[1], "shipping", parts[2], parts[3]);
                return version;
            }
        }
        catch (Exception e)
        {
            Constants.Log.Warning("Could not read the client version from ShooterGame.log: {e}", e);
        }

        return null;
    }

    public static async Task<RestResponse> DoCachedRequestAsync(
        Method method,
        string url,
        bool addRiotAuth,
        bool bypassCache = false,
        bool displayError = true,
        string? userAgent = null
    )
    {
        var attemptCache = method == Method.Get && !bypassCache;
        if (attemptCache)
            if (Constants.UrlToBody.TryGetValue(url, out var res))
                return res;
        var client = new RestClient(url);

        if (userAgent is not null)
        {
            client.AddDefaultHeader("User-Agent", userAgent);
        }

        var request = new RestRequest();
        if (addRiotAuth)
        {
            AddAuthToRequest(request);
        }

        var response = await client.ExecuteAsync(request, method).ConfigureAwait(false);
        if (!response.IsSuccessful && displayError)
        {
            Constants.Log.Error("Request to {url} Failed: {e}", url, response.ErrorException);
            return response;
        }

        if (attemptCache)
            Constants.UrlToBody.TryAdd(url, response);
        return response;
    }
}
