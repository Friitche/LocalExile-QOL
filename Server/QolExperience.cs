using System.Text.Json;
using System.Text.Json.Nodes;
using GameServer.Modding;

/// <summary>
/// QOL XP: how much experience a monster gives, for the character and for the gems (in % of the normal amount, 0 = none),
/// and, by choice, no experience lost on death. It adds to what the other mods do (QOL Campaign's bonus included).
/// </summary>
public sealed class QolExperience(string dataFolder, Action<string> log) : IQolFeature
{
    public sealed record Choices(bool Enabled = false, int Character = 100, int Gems = 100, bool KeepOnDeath = false);
    const int Max = 1000;

    public string Id => "xp";
    public string Name => "QOL XP";
    public string Description => "Choose how much experience you get, and turn off the experience you lose when you die.";
    public bool Enabled => settings.Enabled;
    public string Hint => "";

    readonly object _gate = new();
    volatile Choices settings = new();

    string File_ => Path.Combine(dataFolder, "xp.json");

    public void Load(IModContext mod)
    {
        try { if (File.Exists(File_)) settings = Limited(JsonSerializer.Deserialize<Choices>(File.ReadAllText(File_)) ?? new()); }
        catch (Exception e) { log($"xp.json not read ({e.Message}): QOL XP is off"); }
        GameEvents.Experience.Add(mod.Manifest.Id, Scale);
        GameEvents.DeathPenaltyPct.Add(mod.Manifest.Id, (_, percent) =>
            Task.FromResult(settings is { Enabled: true, KeepOnDeath: true } ? 0m : percent));
    }

    public void Dispose() { }

    // The game asks twice in a row per kill and player: the character's experience, then the gems'.
    [ThreadStatic] static (Player Player, MonsterInfo Monster)? characterDone;

    void Scale(ExperienceGain gain)
    {
        bool gems = characterDone is { } done && ReferenceEquals(done.Player, gain.Player) && ReferenceEquals(done.Monster, gain.Monster);
        characterDone = gems ? null : (gain.Player, gain.Monster);
        var s = settings;
        int percent = gems ? s.Gems : s.Character;
        if (!s.Enabled || percent == 100) return;
        gain.Experience = (uint)Math.Min(Math.Round(gain.Experience * (double)percent / 100), uint.MaxValue);
    }

    public void Enable(bool on) { lock (_gate) Save(settings with { Enabled = on }); }

    void Save(Choices next)
    {
        Directory.CreateDirectory(dataFolder);
        File.WriteAllText(File_ + ".tmp", JsonSerializer.Serialize(next, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(File_ + ".tmp", File_, overwrite: true);
        settings = next;
    }

    static Choices Limited(Choices c) => c with { Character = Math.Clamp(c.Character, 0, Max), Gems = Math.Clamp(c.Gems, 0, Max) };

    public (int Status, JsonNode Json) Route(string method, string target, string body)
    {
        if (target != "/options") return (404, new JsonObject { ["error"] = "not found" });
        if (method == "POST")
        {
            if (JsonNode.Parse(body) is not JsonObject o) return (400, new JsonObject { ["error"] = "not understood" });
            int Number(string name, int now) => o[name] is JsonValue v && v.TryGetValue(out int n) ? n : now;
            lock (_gate)
            {
                var c = settings;
                Save(Limited(c with
                {
                    Character = Number("character", c.Character), Gems = Number("gems", c.Gems),
                    KeepOnDeath = o["keepOnDeath"] is JsonValue k && k.TryGetValue(out bool keep) ? keep : c.KeepOnDeath,
                }));
            }
        }
        var now = settings;
        return (200, new JsonObject { ["character"] = now.Character, ["gems"] = now.Gems, ["keepOnDeath"] = now.KeepOnDeath, ["max"] = Max });
    }
}
