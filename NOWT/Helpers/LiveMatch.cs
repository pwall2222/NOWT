using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows;
using RestSharp;
using RestSharp.Serializers.Json;
using NOWT.Objects;
using NOWT.Properties;
using static NOWT.Helpers.Login;

namespace NOWT.Helpers;

public class LiveMatch
{
    public delegate void UpdateProgress(int percentage);

    public MatchDetails MatchInfo { get; } = new();
    private static Guid Matchid { get; set; }
    private static Guid Partyid { get; set; }
    private static string Stage { get; set; }
    public string QueueId { get; set; }
    public string Status { get; set; }

    private static async Task<bool> CheckAndSetLiveMatchIdAsync()
    {
        var client = new RestClient(
            $"https://glz-{Constants.Shard}-1.{Constants.Region}.a.pvp.net/core-game/v1/players/{Constants.Ppuuid}"
        );
        var request = new RestRequest();
        request.AddHeader("X-Riot-Entitlements-JWT", Constants.EntitlementToken);
        request.AddHeader("Authorization", $"Bearer {Constants.AccessToken}");
        request.AddHeader("X-Riot-ClientPlatform", Constants.Platform);
        request.AddHeader("X-Riot-ClientVersion", Constants.Version);
        var response = await client.ExecuteGetAsync<MatchIDResponse>(request).ConfigureAwait(false);
        if (response.IsSuccessful)
        {
            Matchid = response.Data.MatchId;
            Stage = "core";
            return true;
        }

        client = new RestClient(
            $"https://glz-{Constants.Shard}-1.{Constants.Region}.a.pvp.net/pregame/v1/players/{Constants.Ppuuid}"
        );
        response = await client.ExecuteGetAsync<MatchIDResponse>(request).ConfigureAwait(false);
        if (response.IsSuccessful)
        {
            Matchid = response.Data.MatchId;
            Stage = "pre";
            return true;
        }

        Constants.Log.Error(
            "CheckAndSetLiveMatchIdAsync() failed. Response: {Response}",
            response.ErrorException
        );
        return false;
    }

    public async Task<bool> CheckAndSetPartyIdAsync()
    {
        var client = new RestClient(
            $"https://glz-{Constants.Shard}-1.{Constants.Region}.a.pvp.net/parties/v1/players/{Constants.Ppuuid}"
        );
        var request = new RestRequest();
        request.AddHeader("X-Riot-Entitlements-JWT", Constants.EntitlementToken);
        request.AddHeader("Authorization", $"Bearer {Constants.AccessToken}");
        request.AddHeader("X-Riot-ClientPlatform", Constants.Platform);
        request.AddHeader("X-Riot-ClientVersion", Constants.Version);
        var response = await client.ExecuteGetAsync<PartyIdResponse>(request).ConfigureAwait(false);
        if (!response.IsSuccessful)
            return false;
        Partyid = response.Data.CurrentPartyId;
        return true;
    }

    public static async Task<bool> LiveMatchChecksAsync()
    {
        if (await Checks.CheckLoginAsync().ConfigureAwait(false))
        {
            await LocalRegionAsync().ConfigureAwait(false);
            return await CheckAndSetLiveMatchIdAsync().ConfigureAwait(false);
        }

        if (!await Checks.CheckLocalAsync().ConfigureAwait(false))
            return false;
        await LocalLoginAsync().ConfigureAwait(false);
        await Checks.CheckLoginAsync().ConfigureAwait(false);
        await LocalRegionAsync().ConfigureAwait(false);

        return await CheckAndSetLiveMatchIdAsync().ConfigureAwait(false);
    }

    private static async Task<LiveMatchResponse> GetLiveMatchDetailsAsync()
    {
        RestClient client =
            new(
                $"https://glz-{Constants.Shard}-1.{Constants.Region}.a.pvp.net/core-game/v1/matches/{Matchid}"
            );
        RestRequest request = new();
        request.AddHeader("X-Riot-Entitlements-JWT", Constants.EntitlementToken);
        request.AddHeader("Authorization", $"Bearer {Constants.AccessToken}");
        request.AddHeader("X-Riot-ClientPlatform", Constants.Platform);
        request.AddHeader("X-Riot-ClientVersion", Constants.Version);
        var response = await client
            .ExecuteGetAsync<LiveMatchResponse>(request)
            .ConfigureAwait(false);
        if (response.IsSuccessful)
            return response.Data;
        Constants.Log.Error(
            "GetLiveMatchDetailsAsync() failed. Response: {Response}",
            response.ErrorException
        );
        return null;
    }

    private static async Task<PreMatchResponse> GetPreMatchDetailsAsync()
    {
        RestClient client =
            new(
                $"https://glz-{Constants.Shard}-1.{Constants.Region}.a.pvp.net/pregame/v1/matches/{Matchid}"
            );
        RestRequest request = new();
        request.AddHeader("X-Riot-Entitlements-JWT", Constants.EntitlementToken);
        request.AddHeader("Authorization", $"Bearer {Constants.AccessToken}");
        request.AddHeader("X-Riot-ClientPlatform", Constants.Platform);
        request.AddHeader("X-Riot-ClientVersion", Constants.Version);
        var response = await client
            .ExecuteGetAsync<PreMatchResponse>(request)
            .ConfigureAwait(false);
        if (response.IsSuccessful)
            return response.Data;
        Constants.Log.Error(
            "GetPreMatchDetailsAsync() failed. Response: {Response}",
            response.ErrorException
        );
        return null;
    }

    private static async Task<PartyResponse> GetPartyDetailsAsync()
    {
        RestClient client =
            new(
                $"https://glz-{Constants.Shard}-1.{Constants.Region}.a.pvp.net/parties/v1/parties/{Partyid}"
            );
        RestRequest request = new();
        request.AddHeader("X-Riot-Entitlements-JWT", Constants.EntitlementToken);
        request.AddHeader("Authorization", $"Bearer {Constants.AccessToken}");
        request.AddHeader("X-Riot-ClientPlatform", Constants.Platform);
        request.AddHeader("X-Riot-ClientVersion", Constants.Version);
        var response = await client.ExecuteGetAsync<PartyResponse>(request).ConfigureAwait(false);
        if (response.IsSuccessful)
            return response.Data;
        Constants.Log.Error(
            "GetPreMatchDetailsAsync() failed. Response: {Response}",
            response.ErrorException
        );
        return null;
    }

    private async Task<Player> GetPrePlayerInfo(
        RiotPrePlayer riotPlayer,
        sbyte index,
        Guid[] seasonData,
        PresencesResponse presencesResponse
    )
    {
        Player player = new();
        try
        {
            var cardTask = GetCardAsync(riotPlayer.PlayerIdentity.PlayerCardId, index);
            var historyTask = GetPlayerHistoryAsync(riotPlayer.Subject, seasonData);
            var presenceTask = GetPresenceInfoAsync(riotPlayer.Subject, presencesResponse);

            await Task.WhenAll(cardTask, historyTask, presenceTask).ConfigureAwait(false);

            player.IdentityData = cardTask.Result;
            player.RankData = historyTask.Result;
            player.PlayerUiData = presenceTask.Result;
            player.IgnData = await GetIgcUsernameAsync(
                    riotPlayer.Subject,
                    riotPlayer.PlayerIdentity.Incognito,
                    false
                )
                .ConfigureAwait(false);
            player.AccountLevel = !riotPlayer.PlayerIdentity.HideAccountLevel
                ? riotPlayer.PlayerIdentity.AccountLevel.ToString()
                : "-";
            player.TeamId = "Blue";
            player.Active = Visibility.Visible;
        }
        catch (Exception e)
        {
            Constants.Log.Error("GetPlayerInfo() (PRE) failed for player {index}: {e}", index, e);
        }

        return player;
    }

    private async Task<Player> GetLivePlayerInfo(
        RiotLivePlayer riotPlayer,
        sbyte index,
        Guid[] seasonData,
        PresencesResponse presencesResponse
    )
    {
        Player player = new();
        try
        {
            var agentTask = GetAgentInfoAsync(riotPlayer.CharacterId);
            var playerTask = GetPlayerHistoryAsync(riotPlayer.Subject, seasonData);
            var skinTask = GetMatchSkinInfoAsync(
                index,
                riotPlayer.Subject,
                riotPlayer.PlayerIdentity.PlayerCardId
            );
            var presenceTask = GetPresenceInfoAsync(riotPlayer.Subject, presencesResponse);

            await Task.WhenAll(agentTask, playerTask, skinTask, presenceTask).ConfigureAwait(false);

            player.IdentityData = agentTask.Result;
            player.RankData = playerTask.Result;
            player.SkinData = skinTask.Result;
            player.PlayerUiData = presenceTask.Result;
            player.IgnData = await GetIgcUsernameAsync(
                    riotPlayer.Subject,
                    riotPlayer.PlayerIdentity.Incognito,
                    false
                )
                .ConfigureAwait(false);
            player.AccountLevel = !riotPlayer.PlayerIdentity.HideAccountLevel
                ? riotPlayer.PlayerIdentity.AccountLevel.ToString()
                : "-";
            player.TeamId = riotPlayer.TeamId;
            player.Active = Visibility.Visible;
        }
        catch (Exception e)
        {
            Constants.Log.Error("GetPlayerInfo() (LIVE) failed for player {index}: {e}", index, e);
        }

        return player;
    }

    private async Task GetPrePlayers(
        List<Task<Player>> playerTasks,
        PreMatchResponse matchIdInfo,
        Guid[] seasonData,
        PresencesResponse presencesResponse
    )
    {
        Task sTask = Task.Run(
            async () => seasonData = await GetSeasonsAsync().ConfigureAwait(false)
        );
        Task pTask = Task.Run(
            async () => presencesResponse = await GetPresencesAsync().ConfigureAwait(false)
        );
        await Task.WhenAll(sTask, pTask).ConfigureAwait(false);
        sbyte index = 0;

        foreach (var riotPlayer in matchIdInfo.AllyTeam.Players)
        {
            playerTasks.Add(GetPrePlayerInfo(riotPlayer, index, seasonData, presencesResponse));
            index++;
        }
    }

    private async Task GetLivePlayers(
        List<Task<Player>> playerTasks,
        LiveMatchResponse matchIdInfo,
        Guid[] seasonData,
        PresencesResponse presencesResponse
    )
    {
        Task sTask = Task.Run(
            async () => seasonData = await GetSeasonsAsync().ConfigureAwait(false)
        );
        Task pTask = Task.Run(
            async () => presencesResponse = await GetPresencesAsync().ConfigureAwait(false)
        );
        await Task.WhenAll(sTask, pTask).ConfigureAwait(false);
        sbyte index = 0;

        foreach (var riotPlayer in matchIdInfo.Players)
        {
            if (riotPlayer.IsCoach)
                continue;

            playerTasks.Add(GetLivePlayerInfo(riotPlayer, index, seasonData, presencesResponse));

            index++;
        }
    }

    private async Task<dynamic> GetMatchResponse()
    {
        if (Stage == "pre")
        {
            return await GetPreMatchDetailsAsync().ConfigureAwait(false);
        }
        return await GetLiveMatchDetailsAsync().ConfigureAwait(false);
    }

    private async Task GetPlayers(
        UpdateProgress updateProgress,
        List<Task<Player>> playerTasks,
        Guid[] seasonData,
        PresencesResponse presencesResponse
    )
    {
        var matchIdInfo = await GetMatchResponse();
        updateProgress(10);

        if (matchIdInfo == null)
            return;

        if (Stage == "pre")
        {
            await GetPrePlayers(playerTasks, matchIdInfo, seasonData, presencesResponse);
            return;
        }
        await GetLivePlayers(playerTasks, matchIdInfo, seasonData, presencesResponse);
    }

    private void AddPlayerParties(List<Player> playerList)
    {
        var playerPartyColors = new List<string>
        {
            "Red",
            "#32e2b2",
            "DarkOrange",
            "White",
            "DeepSkyBlue",
            "MediumPurple",
            "SaddleBrown"
        };
        List<string> newArray = new();
        newArray.AddRange(Enumerable.Repeat("Transparent", playerList.Count));

        for (var i = 0; i < playerList.Count; i++)
        {
            if (playerList[i].PlayerUiData is null)
                continue;

            var colourused = false;
            var id = playerList[i].PlayerUiData.PartyUuid;
            for (var j = i; j < playerList.Count; j++)
            {
                if (
                    newArray[i] != "Transparent"
                    || playerList[i] == playerList[j]
                    || playerList[j].PlayerUiData?.PartyUuid != id
                    || id == Guid.Empty
                )
                    continue;
                newArray[j] = playerPartyColors[0];
                colourused = true;
            }

            if (!colourused)
                continue;
            newArray[i] = playerPartyColors[0];
            playerPartyColors.RemoveAt(0);
        }
        for (var i = 0; i < playerList.Count; i++)
            playerList[i].PlayerUiData.PartyColour = newArray[i];
    }

    public async Task<List<Player>> LiveMatchOutputAsync(UpdateProgress updateProgress)
    {
        var playerList = new List<Player>();
        var playerTasks = new List<Task<Player>>();
        var seasonData = new Guid[4];
        var presencesResponse = new PresencesResponse();

        await GetPlayers(updateProgress, playerTasks, seasonData, presencesResponse);

        playerList.AddRange(await Task.WhenAll(playerTasks).ConfigureAwait(false));
        updateProgress(75);

        try
        {
            AddPlayerParties(playerList);
            updateProgress(100);
        }
        catch (Exception e)
        {
            Constants.Log.Error("LiveMatchOutputAsync() party colour failed: {e}", e);
        }

        return playerList;
    }

    private async Task<Player> GetPartyPlayerInfo(Member riotPlayer, sbyte index, Guid[] seasonData)
    {
        Player player = new();

        var cardTask = GetCardAsync(riotPlayer.PlayerIdentity.PlayerCardId, index);
        var historyTask = GetMatchHistoryAsync(riotPlayer.Subject);
        var playerTask = GetPlayerHistoryAsync(riotPlayer.Subject, seasonData);

        await Task.WhenAll(cardTask, historyTask, playerTask).ConfigureAwait(false);

        player.IdentityData = cardTask.Result;
        player.MatchHistoryData = historyTask.Result;
        player.RankData = playerTask.Result;
        player.PlayerUiData = new PlayerUIData
        {
            BackgroundColour = "#252A40",
            PartyUuid = Partyid,
            PartyColour = "Transparent",
            Puuid = riotPlayer.PlayerIdentity.Subject
        };
        player.IgnData = await GetIgcUsernameAsync(riotPlayer.Subject, false, true)
            .ConfigureAwait(false);
        player.AccountLevel = !riotPlayer.PlayerIdentity.HideAccountLevel
            ? riotPlayer.PlayerIdentity.AccountLevel.ToString()
            : "-";
        player.TeamId = "Blue";
        player.Active = Visibility.Visible;
        return player;
    }

    private async Task GetPartyPlayers(PartyResponse partyInfo, List<Task<Player>> playerTasks)
    {
        if (partyInfo == null)
            return;

        var seasonData = await GetSeasonsAsync().ConfigureAwait(false);
        sbyte index = 0;

        foreach (var riotPlayer in partyInfo.Members)
        {
            playerTasks.Add(GetPartyPlayerInfo(riotPlayer, index, seasonData));
            index++;
        }
    }

    public async Task<List<Player>> PartyOutputAsync()
    {
        var playerList = new List<Player>();
        var playerTasks = new List<Task<Player>>();
        var partyInfo = await GetPartyDetailsAsync().ConfigureAwait(false);

        await GetPartyPlayers(partyInfo, playerTasks);

        playerList.AddRange(await Task.WhenAll(playerTasks).ConfigureAwait(false));

        return playerList;
    }

    private static async Task<IgnData> GetIgcUsernameAsync(
        Guid puuid,
        bool isIncognito,
        bool inParty
    )
    {
        IgnData ignData = new();
        ignData.TrackerEnabled = Visibility.Hidden;
        ignData.TrackerDisabled = Visibility.Visible;

        if (isIncognito && !inParty)
        {
            ignData.Username = "----";
            return ignData;
        }

        ignData.Username = await GetNameServiceGetUsernameAsync(puuid).ConfigureAwait(false);

        var trackerUri = await TrackerAsync(ignData.Username).ConfigureAwait(false);

        if (trackerUri != null)
        {
            ignData.TrackerEnabled = Visibility.Visible;
            ignData.TrackerDisabled = Visibility.Collapsed;
            ignData.TrackerUri = trackerUri;
            ignData.Username = ignData.Username + " 🔗";
        }

        return ignData;
    }

    private static async Task<IdentityData> GetAgentInfoAsync(Guid agentid)
    {
        IdentityData identityData = new();

        if (agentid == Guid.Empty)
        {
            Constants.Log.Error("GetAgentInfoAsync Failed: AgentID is empty");
            identityData.Image = null;
            identityData.Name = "";
            return identityData;
        }

        identityData.Image = new Uri(
            Constants.LocalAppDataPath + $"\\ValAPI\\agentsimg\\{agentid}.png"
        );
        var agents = JsonSerializer.Deserialize<Dictionary<Guid, string>>(
            await File.ReadAllTextAsync(Constants.LocalAppDataPath + "\\ValAPI\\agents.json")
                .ConfigureAwait(false)
        );
        agents.TryGetValue(agentid, out var agentName);
        identityData.Name = agentName;
        return identityData;
    }

    private static async Task<IdentityData> GetCardAsync(Guid cardid, sbyte index)
    {
        if (cardid != Guid.Empty)
        {
            var cards = JsonSerializer.Deserialize<Dictionary<Guid, ValNameImage>>(
                await File.ReadAllTextAsync(Constants.LocalAppDataPath + "\\ValAPI\\cards.json")
                    .ConfigureAwait(false)
            );
            cards.TryGetValue(cardid, out var card);
            return new IdentityData
            {
                Image = card.Image,
                Name = Resources.Player + " " + (index + 1)
            };
        }

        Constants.Log.Error("GetCardAsync Failed: CardID is empty");
        return new IdentityData();
    }

    private static async Task<SkinData> GetMatchSkinInfoAsync(
        sbyte playerno,
        Guid subject,
        Guid cardid
    )
    {
        var response = await DoCachedRequestAsync(
                Method.Get,
                $"https://glz-{Constants.Shard}-1.{Constants.Region}.a.pvp.net/core-game/v1/matches/{Matchid}/loadouts",
                true
            )
            .ConfigureAwait(false);
        if (response.IsSuccessful)
        {
            var content = JsonSerializer.Deserialize<MatchLoadoutsResponse>(response.Content);
            var loadouts = content?.Loadouts ?? Array.Empty<LoadoutElement>();

            // Find the player's loadout by their ID. The list doesn't always follow the order
            // of the players list, so going by position can show someone else's skins.
            // Fall back to the position only when the response carries no player IDs.
            var hasSubjects = loadouts.Any(
                l => l.Subject != Guid.Empty || (l.Loadout != null && l.Loadout.Subject != Guid.Empty)
            );
            var entry = hasSubjects
                ? loadouts.FirstOrDefault(
                    l => l.Subject == subject || (l.Loadout != null && l.Loadout.Subject == subject)
                )
                : playerno < loadouts.Length
                    ? loadouts[playerno]
                    : null;

            if (entry?.Loadout != null)
                return await GetSkinInfoAsync(entry.Loadout, cardid).ConfigureAwait(false);

            Constants.Log.Error("GetMatchSkinInfoAsync: no loadout found for {Subject}", subject);
            return new SkinData();
        }

        Constants.Log.Error("GetMatchSkinInfoAsync Failed: {e}", response.ErrorException);
        return new SkinData();
    }

    private static async Task<SkinData> GetPreSkinInfoAsync(sbyte playerno, Guid cardid)
    {
        var response = await DoCachedRequestAsync(
                Method.Get,
                $"https://glz-{Constants.Shard}-1.{Constants.Region}.a.pvp.net/pregame/v1/matches/{Matchid}/loadouts",
                true
            )
            .ConfigureAwait(false);
        if (response.IsSuccessful)
            try
            {
                var content = JsonSerializer.Deserialize<PreMatchLoadoutsResponse>(
                    response.Content
                );
                return await GetSkinInfoAsync(content.Loadouts[playerno], cardid);
            }
            catch
            {
                // ignored
            }

        Constants.Log.Error("GetPreSkinInfoAsync Failed: {e}", response.ErrorException);
        return new SkinData();
    }

    // Socket that holds the equipped skin chroma on every weapon in a loadout.
    private const string SkinSocketId = "3ad1b2b2-acdb-4524-852f-954a76ddae0a";

    private static async Task<SkinData> GetSkinInfoAsync(LoadoutLoadout loadout, Guid cardid)
    {
        Dictionary<Guid, ValCard> cards = null;
        Dictionary<Guid, ValNameImage> sprays = null;
        Dictionary<Guid, ValNameImage> skins = null;
        try
        {
            skins = JsonSerializer.Deserialize<Dictionary<Guid, ValNameImage>>(
                await File.ReadAllTextAsync(
                        Constants.LocalAppDataPath + "\\ValAPI\\skinchromas.json"
                    )
                    .ConfigureAwait(false)
            );
            cards = JsonSerializer.Deserialize<Dictionary<Guid, ValCard>>(
                await File.ReadAllTextAsync(Constants.LocalAppDataPath + "\\ValAPI\\cards.json")
                    .ConfigureAwait(false)
            );
            sprays = JsonSerializer.Deserialize<Dictionary<Guid, ValNameImage>>(
                await File.ReadAllTextAsync(Constants.LocalAppDataPath + "\\ValAPI\\sprays.json")
                    .ConfigureAwait(false)
            );
        }
        catch (Exception e)
        {
            Constants.Log.Error("GetSkinInfoAsync failed: {e}", e);
        }

        ValNameImage defNI = new();
        ValCard card = SafeDict.GetValue(cards, cardid, new ValCard());

        // Every lookup is defensive: a weapon missing from the loadout, or a skin that
        // valorant-api.com doesn't list yet, blanks that one slot instead of the whole player.
        ValNameImage Skin(string weaponId)
        {
            if (
                loadout?.Items is null
                || !loadout.Items.TryGetValue(weaponId, out var item)
                || item?.Sockets is null
                || !item.Sockets.TryGetValue(SkinSocketId, out var socket)
                || socket?.Item is null
            )
                return defNI;
            return SafeDict.GetValue(skins, socket.Item.Id, defNI);
        }

        ValNameImage Spray(int slot)
        {
            var selections = loadout?.Sprays?.SpraySelections;
            if (selections is null || slot >= selections.Length)
                return defNI;
            return SafeDict.GetValue(sprays, selections[slot].AssetId, defNI);
        }

        var spray1 = Spray(0);
        var spray2 = Spray(1);
        var spray3 = Spray(2);
        var spray4 = Spray(3);

        var classic = Skin("29a0cfab-485b-f5d5-779a-b59f85e204a8");
        var shorty = Skin("42da8ccc-40d5-affc-beec-15aa47b42eda");
        var frenzy = Skin("44d4e95c-4157-0037-81b2-17841bf2e8e3");
        var ghost = Skin("1baa85b4-4c70-1284-64bb-6481dfc3bb4e");
        var bandit = Skin("410b2e0b-4ceb-1321-1727-20858f7f3477");
        var sheriff = Skin("e336c6b8-418d-9340-d77f-7a9e4cfe0702");
        var stinger = Skin("f7e1b454-4ad4-1063-ec0a-159e56b58941");
        var spectre = Skin("462080d1-4035-2937-7c09-27aa2a5c27a7");
        var bucky = Skin("910be174-449b-c412-ab22-d0873436b21b");
        var judge = Skin("ec845bf4-4f79-ddda-a3da-0db3774b2794");
        var bulldog = Skin("ae3de142-4d85-2547-dd26-4e90bed35cf7");
        var guardian = Skin("4ade7faa-4cf1-8376-95ef-39884480959b");
        var phantom = Skin("ee8e8d15-496b-07ac-e5f6-8fae5d4c7b1a");
        var vandal = Skin("9c82e19d-4575-0200-1a81-3eacf00cf872");
        var warden = Skin("8db0a1bf-4a50-832a-4566-faaaa6d250ca");
        var marshal = Skin("c4883e50-4494-202c-3ec3-6b8a9284f00b");
        var outlaw = Skin("5f0aaf7a-4289-3998-d5ff-eb9a5cf7ef5c");
        var operatorSkin = Skin("a03b24d3-4319-996d-0f8c-94bbfba1dfc7");
        var ares = Skin("55d8a0f4-4274-ca67-fe2c-06ab45efdf58");
        var odin = Skin("63e6c2b6-4a8e-869c-3d4c-e38355226584");
        var melee = Skin("2f59173c-4bed-b6c3-2191-dea9b58be9c7");

        return new SkinData
        {
            CardImage = card.Image,
            LargeCardImage = card.FullImage,
            CardName = card.Name,
            Spray1Image = spray1.Image,
            Spray1Name = spray1.Name,
            Spray2Image = spray2.Image,
            Spray2Name = spray2.Name,
            Spray3Image = spray3.Image,
            Spray3Name = spray3.Name,
            Spray4Image = spray4.Image,
            Spray4Name = spray4.Name,
            ClassicImage = classic.Image,
            ClassicName = classic.Name,
            ShortyImage = shorty.Image,
            ShortyName = shorty.Name,
            FrenzyImage = frenzy.Image,
            FrenzyName = frenzy.Name,
            GhostImage = ghost.Image,
            GhostName = ghost.Name,
            BanditImage = bandit.Image,
            BanditName = bandit.Name,
            SheriffImage = sheriff.Image,
            SheriffName = sheriff.Name,
            StingerImage = stinger.Image,
            StingerName = stinger.Name,
            SpectreImage = spectre.Image,
            SpectreName = spectre.Name,
            BuckyImage = bucky.Image,
            BuckyName = bucky.Name,
            JudgeImage = judge.Image,
            JudgeName = judge.Name,
            BulldogImage = bulldog.Image,
            BulldogName = bulldog.Name,
            GuardianImage = guardian.Image,
            GuardianName = guardian.Name,
            PhantomImage = phantom.Image,
            PhantomName = phantom.Name,
            VandalImage = vandal.Image,
            VandalName = vandal.Name,
            WardenImage = warden.Image,
            WardenName = warden.Name,
            MarshalImage = marshal.Image,
            MarshalName = marshal.Name,
            OutlawImage = outlaw.Image,
            OutlawName = outlaw.Name,
            OperatorImage = operatorSkin.Image,
            OperatorName = operatorSkin.Name,
            AresImage = ares.Image,
            AresName = ares.Name,
            OdinImage = odin.Image,
            OdinName = odin.Name,
            MeleeImage = melee.Image,
            MeleeName = melee.Name
        };
    }

    public static async Task<MatchHistoryData> GetMatchHistoryAsync(Guid puuid)
    {
        MatchHistoryData history =
            new()
            {
                PreviousGameColours = new string[3] { "#7f7f7f", "#7f7f7f", "#7f7f7f" },
                PreviousGames = new int[3]
            };

        try
        {
            if (puuid == Guid.Empty)
            {
                Constants.Log.Error("GetMatchHistoryAsync: Puuid is null");
                return history;
            }
            var response = await DoCachedRequestAsync(
                    Method.Get,
                    $"https://pd.{Constants.Region}.a.pvp.net/mmr/v1/players/{puuid}/competitiveupdates?queue=competitive",
                    true
                )
                .ConfigureAwait(false);
            if (!response.IsSuccessful)
            {
                Constants.Log.Error(
                    "GetMatchHistoryAsync request failed: {e}",
                    response.ErrorException
                );
                return history;
            }

            var options = new JsonSerializerOptions
            {
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault
            };
            var content = JsonSerializer.Deserialize<CompetitiveUpdatesResponse>(
                response.Content,
                options
            );

            if (content?.Matches is not { Length: > 0 })
            {
                return history;
            }

            history.RankProgress = content.Matches[0].RankedRatingAfterUpdate;

            for (int i = 0; i < 3; i++)
            {
                if (i >= content.Matches.Length)
                    break;
                var match = content.Matches[i].RankedRatingEarned;
                history.PreviousGames[i] = Math.Abs(match);
                history.PreviousGameColours[i] = match switch
                {
                    > 0 => "#32e2b2",
                    < 0 => "#ff4654",
                    _ => "#7f7f7f"
                };
            }
        }
        catch (Exception e)
        {
            Constants.Log.Error("GetMatchHistoryAsync failed: {e}", e);
        }

        return history;
    }

    private static async Task<RankData> GetPlayerHistoryAsync(Guid puuid, Guid[] seasonData)
    {
        var rankData = new RankData();
        var ranks = new int[4];

        rankData.RankImages = new Uri[ranks.Length];
        rankData.RankNames = new string[ranks.Length];
        Array.Fill(
            rankData.RankImages,
            new Uri(Constants.LocalAppDataPath + $"\\ValAPI\\ranksimg\\0.png")
        );
        Array.Fill(rankData.RankNames, "UNRATED");

        if (puuid == Guid.Empty)
        {
            Constants.Log.Error("GetPlayerHistoryAsync Failed: PUUID is empty");
            return rankData;
        }
        var response = await DoCachedRequestAsync(
                Method.Get,
                $"https://pd.{Constants.Region}.a.pvp.net/mmr/v1/players/{puuid}",
                true
            )
            .ConfigureAwait(false);

        if (!response.IsSuccessful || string.IsNullOrEmpty(response.Content))
        {
            Constants.Log.Error(
                "GetPlayerHistoryAsync Failed: {Status} {e}",
                response.StatusCode,
                response.ErrorException
            );
            return rankData;
        }

        var options = new JsonSerializerOptions
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault
        };
        var content = JsonSerializer.Deserialize<MmrResponse>(response.Content, options);

        var seasonInfoRaw = content?.QueueSkills?.Competitive?.SeasonalInfoBySeasonId?.Act;
        if (seasonInfoRaw is null)
        {
            Constants.Log.Information(
                "GetPlayerHistoryAsync: no competitive history for {Puuid}",
                puuid
            );
        }
        else
        {
            var seasonInfo = new Dictionary<string, JsonElement>(
                seasonInfoRaw,
                StringComparer.OrdinalIgnoreCase
            );
            for (int i = 0; i < ranks.Length; i++)
            {
                if (seasonData[i] == Guid.Empty)
                    continue;
                if (!seasonInfo.TryGetValue(seasonData[i].ToString(), out var actJsonElement))
                    continue;

                var act = actJsonElement.Deserialize<ActInfo>();
                var rank = act?.CompetitiveTier ?? 0;

                if (rank is 1 or 2)
                    rank = 0;
                // Before Ascendant was added, Immortal and Radiant were three tiers lower.
                if (rank >= 21 && Constants.BeforeAscendantSeasons.Contains(seasonData[i]))
                    rank += 3;

                ranks[i] = rank;
            }
        }

        // If the current act couldn't be worked out at all (Riot's content service and
        // valorant-api.com both failed), still show the rank from the player's latest
        // competitive game rather than leaving everyone as unrated.
        if (
            seasonData[0] == Guid.Empty
            && content?.LatestCompetitiveUpdate is { TierAfterUpdate: > 2 } latest
        )
            ranks[0] = latest.TierAfterUpdate;

        if (ranks[0] >= 24 && seasonData[0] != Guid.Empty)
        {
            // Leaderboards live on the shard (Constants.Region) with the region as affinity
            // (Constants.Shard). The two only differ for LATAM and BR.
            var leaderboardResponse = await DoCachedRequestAsync(
                    Method.Get,
                    $"https://pd.{Constants.Region}.a.pvp.net/mmr/v1/leaderboards/affinity/{Constants.Shard}/queue/competitive/season/{seasonData[0]}?startIndex=0&size=0",
                    true
                )
                .ConfigureAwait(false);
            if (leaderboardResponse.Content != null && leaderboardResponse.IsSuccessful)
            {
                var leaderboardcontent = JsonSerializer.Deserialize<LeaderboardsResponse>(
                    leaderboardResponse.Content
                );
                try
                {
                    rankData.MaxRr = leaderboardcontent.TierDetails[
                        ranks[0].ToString()
                    ].RankedRatingThreshold;
                }
                catch (Exception e)
                {
                    Constants.Log.Error(
                        "GetPlayerHistoryAsync Failed; leaderboardcontent error: {e}",
                        e
                    );
                }
            }
            else
            {
                Constants.Log.Error(
                    "GetPlayerHistoryAsync Failed; leaderboardResponse error: {e}",
                    leaderboardResponse.ErrorException
                );
            }
        }

        try
        {
            var rankNames = JsonSerializer.Deserialize<Dictionary<int, string>>(
                await File.ReadAllTextAsync(
                        Constants.LocalAppDataPath + "\\ValAPI\\competitivetiers.json"
                    )
                    .ConfigureAwait(false)
            );

            for (int i = 0; i < ranks.Length; i++)
            {
                rankNames.TryGetValue(ranks[i], out var rank);
                rankData.RankImages[i] = new Uri(
                    Constants.LocalAppDataPath + $"\\ValAPI\\ranksimg\\{ranks[i]}.png"
                );
                rankData.RankNames[i] = rank;
            }
        }
        catch (Exception e)
        {
            Constants.Log.Error("GetPlayerHistoryAsync Failed; rank dictionary error: {e}", e);
        }

        return rankData;
    }

    private sealed record ActWindow(Guid Id, DateTimeOffset Start, DateTimeOffset End, bool IsActive);

    // Returns the current act followed by the three before it, newest first.
    // Entries stay Guid.Empty when they can't be found.
    private static async Task<Guid[]> GetSeasonsAsync()
    {
        var seasonData = new Guid[4];
        try
        {
            var acts = await GetActsFromContentServiceAsync().ConfigureAwait(false);
            if (acts.Count == 0)
                acts = await GetActsFromValApiAsync().ConfigureAwait(false);
            if (acts.Count == 0)
            {
                Constants.Log.Error("GetSeasonsAsync Failed: no act list available");
                return seasonData;
            }

            // Sort by start time instead of trusting the order of the response.
            var now = DateTimeOffset.UtcNow;
            var ordered = acts.OrderByDescending(act => act.Start).ToList();
            var current = ordered.FindIndex(act => act.IsActive);
            if (current < 0)
                current = ordered.FindIndex(act => act.Start <= now);
            if (current < 0)
            {
                Constants.Log.Error("GetSeasonsAsync Failed: no current act");
                return seasonData;
            }

            for (var i = 0; i < seasonData.Length && current + i < ordered.Count; i++)
                seasonData[i] = ordered[current + i].Id;
        }
        catch (Exception e)
        {
            Constants.Log.Error("GetSeasonsAsync Failed: {Exception}", e);
        }

        return seasonData;
    }

    private static async Task<List<ActWindow>> GetActsFromContentServiceAsync()
    {
        // Any failure here returns an empty list so GetSeasonsAsync falls back to valorant-api.com.
        RestResponse response;
        ContentResponse data;
        try
        {
            response = await DoCachedRequestAsync(
                    Method.Get,
                    $"https://shared.{Constants.Region}.a.pvp.net/content-service/v3/content",
                    true
                )
                .ConfigureAwait(false);

            if (!response.IsSuccessful || string.IsNullOrEmpty(response.Content))
            {
                Constants.Log.Warning(
                    "content-service returned {Status}; falling back to valorant-api.com seasons",
                    response.StatusCode
                );
                return new List<ActWindow>();
            }

            data = JsonSerializer.Deserialize<ContentResponse>(response.Content);
        }
        catch (Exception e)
        {
            Constants.Log.Warning(
                "content-service request failed; falling back to valorant-api.com seasons: {e}",
                e
            );
            return new List<ActWindow>();
        }

        return (data?.Seasons ?? Array.Empty<Event>())
            .Where(
                season =>
                    string.Equals(season.Type, "act", StringComparison.OrdinalIgnoreCase)
                    && !season.DevelopmentOnly
            )
            .Select(
                season =>
                    new ActWindow(
                        season.Id,
                        ParseTime(season.StartTime),
                        ParseTime(season.EndTime),
                        season.IsActive
                    )
            )
            .ToList();
    }

    private static async Task<List<ActWindow>> GetActsFromValApiAsync()
    {
        var response = await DoCachedRequestAsync(
                Method.Get,
                "https://valorant-api.com/v1/seasons",
                false
            )
            .ConfigureAwait(false);

        if (!response.IsSuccessful || string.IsNullOrEmpty(response.Content))
            return new List<ActWindow>();

        var data = JsonSerializer.Deserialize<ValApiSeasonsResponse>(response.Content);
        var now = DateTimeOffset.UtcNow;
        return (data?.Data ?? Array.Empty<ValApiSeason>())
            .Where(season => season.Type?.EndsWith("::Act", StringComparison.Ordinal) == true)
            .Select(
                season =>
                    new ActWindow(
                        season.Uuid,
                        season.StartTime,
                        season.EndTime,
                        season.StartTime <= now && now < season.EndTime
                    )
            )
            .ToList();
    }

    private static DateTimeOffset ParseTime(string value) =>
        DateTimeOffset.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal,
            out var time
        )
            ? time
            : DateTimeOffset.MinValue;

    private static async Task<Uri> TrackerAsync(string username)
    {
        if (string.IsNullOrEmpty(username))
            return null;
        try
        {
            var encodedUsername = Uri.EscapeDataString(username);
            var url = new Uri(
                "https://api.tracker.network/api/v2/valorant/standard/profile/riot/"
                    + encodedUsername
            );
            var response = await DoCachedRequestAsync(
                    Method.Get,
                    url.ToString(),
                    false,
                    false,
                    false,
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/87.0.4280.141 Safari/537.36 OverwolfClient/0.190.0.13"
                )
                .ConfigureAwait(false);
            var numericStatusCode = (short)response.StatusCode;
            if (numericStatusCode == 200)
                return new Uri("https://tracker.gg/valorant/profile/riot/" + encodedUsername);
        }
        catch (Exception e)
        {
            Constants.Log.Error("TrackerAsync Failed: {Exception}", e);
        }
        return null;
    }

    private static async Task<PresencesResponse> GetPresencesAsync()
    {
        var options = new RestClientOptions($"https://127.0.0.1:{Constants.Port}/chat/v4/presences")
        {
            RemoteCertificateValidationCallback = (sender, certificate, chain, sslPolicyErrors) =>
                true
        };
        var client = new RestClient(
            options,
            configureSerialization: serializer =>
                serializer.UseSystemTextJson(
                    new JsonSerializerOptions
                    {
                        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault
                    }
                )
        );
        var base64String = "";
        try
        {
            base64String = Convert.ToBase64String(
                Encoding.UTF8.GetBytes($"riot:{Constants.LPassword}")
            );
        }
        catch (Exception e)
        {
            Constants.Log.Error("GetPresencesAsync Failed; To Base 64 failed: {Exception}", e);
            return null;
        }

        var request = new RestRequest()
            .AddHeader("Authorization", $"Basic {base64String}")
            .AddHeader("X-Riot-ClientPlatform", Constants.Platform)
            .AddHeader("X-Riot-ClientVersion", Constants.Version);
        var response = await client
            .ExecuteGetAsync<PresencesResponse>(request)
            .ConfigureAwait(false);
        if (response.IsSuccessful)
            return response.Data;
        Constants.Log.Error(
            "GetPresencesAsync Failed: {e}. Presences: {presences}",
            response.ErrorException,
            response.Data
        );
        return null;
    }

    private async Task<PlayerUIData> GetPresenceInfoAsync(Guid puuid, PresencesResponse presences)
    {
        PlayerUIData playerUiData = new() { BackgroundColour = "#252A40", Puuid = puuid };

        try
        {
            var friend = presences.Presences.First(friend => friend.Puuid == puuid);
            var json = Encoding.UTF8.GetString(Convert.FromBase64String(friend.Private));
            var content = JsonSerializer.Deserialize<PresencesPrivate>(json);
            if (content == null)
                return playerUiData;

            playerUiData.PartyUuid = content.EffectivePartyId;

            if (puuid != Constants.Ppuuid)
                return playerUiData;

            var maps = new Dictionary<string, ValMap>(
                JsonSerializer.Deserialize<Dictionary<string, ValMap>>(
                    await File.ReadAllTextAsync(Constants.LocalAppDataPath + "\\ValAPI\\maps.json")
                        .ConfigureAwait(false)
                ) ?? new Dictionary<string, ValMap>(),
                StringComparer.OrdinalIgnoreCase
            );

            var matchMap = content.EffectiveMatchMap;
            if (!string.IsNullOrEmpty(matchMap) && maps.TryGetValue(matchMap, out var map))
            {
                MatchInfo.Map = map.Name;
                MatchInfo.MapImage = new Uri(
                    Constants.LocalAppDataPath + $"\\ValAPI\\mapsimg\\{map.UUID}.png"
                );
            }
            else
            {
                Constants.Log.Warning("GetPresenceInfoAsync: unknown map {Map}", matchMap);
            }

            playerUiData.BackgroundColour = "#181E34";
            Constants.PPartyId = content.EffectivePartyId;

            if (content.EffectiveProvisioningFlow == "CustomGame")
            {
                MatchInfo.GameMode = "Custom";
                MatchInfo.GameModeImage = new Uri(
                    Constants.LocalAppDataPath
                        + "\\ValAPI\\gamemodeimg\\96bd3920-4f36-d026-2b28-c683eb0bcac5.png"
                );
                return playerUiData;
            }
            var textInfo = new CultureInfo("en-US", false).TextInfo;

            var gameModeName = "";
            var gameModeId = Guid.Parse("96bd3920-4f36-d026-2b28-c683eb0bcac5");
            QueueId = content.EffectiveQueueId;
            Status = content.EffectiveSessionLoopState;

            switch (QueueId)
            {
                case "competitive":
                    gameModeName = "Competitive";
                    break;
                case "unrated":
                    gameModeName = "Unrated";
                    break;
                case "deathmatch":
                    gameModeId = Guid.Parse("a8790ec5-4237-f2f0-e93b-08a8e89865b2");
                    break;
                case "spikerush":
                    gameModeId = Guid.Parse("e921d1e6-416b-c31f-1291-74930c330b7b");
                    break;
                case "ggteam":
                    gameModeId = Guid.Parse("a4ed6518-4741-6dcb-35bd-f884aecdc859");
                    break;
                case "newmap":
                    gameModeName = "New Map";
                    break;
                case "onefa":
                    gameModeId = Guid.Parse("4744698a-4513-dc96-9c22-a9aa437e4a58");
                    break;
                case "snowball":
                    gameModeId = Guid.Parse("57038d6d-49b1-3a74-c5ef-3395d9f23a97");
                    break;
                case "hurm":
                    gameModeId = Guid.Parse("e086db66-47fd-e791-ca81-06a645ac7661");
                    break;
                case "swiftplay":
                    gameModeId = Guid.Parse("5d0f264b-4ebe-cc63-c147-809e1374484b");
                    break;
                default:
                    gameModeName = string.IsNullOrEmpty(QueueId)
                        ? ""
                        : textInfo.ToTitleCase(QueueId);
                    break;
            }

            MatchInfo.GameMode = gameModeName;

            if (string.IsNullOrEmpty(gameModeName))
            {
                var gamemodes = JsonSerializer.Deserialize<Dictionary<Guid, string>>(
                    await File.ReadAllTextAsync(
                            Constants.LocalAppDataPath + "\\ValAPI\\gamemode.json"
                        )
                        .ConfigureAwait(false)
                );
                gamemodes.TryGetValue(gameModeId, out var gamemode);
                MatchInfo.GameMode = gamemode;
            }

            MatchInfo.GameModeImage = new Uri(
                Constants.LocalAppDataPath + $"\\ValAPI\\gamemodeimg\\{gameModeId}.png"
            );
        }
        catch (InvalidOperationException)
        {
            return playerUiData;
        }
        catch (Exception e)
        {
            Constants.Log.Error("GetPresenceInfoAsync Failed; To Base 64 failed: {Exception}", e);
        }

        return playerUiData;
    }
}
