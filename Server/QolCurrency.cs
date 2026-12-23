using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using GameServer.Core.Protocol.Instance;
using GameServer.Modding;

/// <summary>
/// QOL Vacuum: gold and currency near the player are picked up by themselves, and by choice divination cards, scarabs
/// and the other fragments. A stack is taken only when all of it fits, an item that doesn't stack only into a free cell;
/// only the player's own or shared drops, never items the player dropped.
///
/// Based on Currency Aura 1.3.0 by EveryDayEngineering (github.com/LocalExile/LocalExile-Mods, Apache License 2.0). Changed
/// here: gold, a larger radius, settings on the QOL page, and the wait before a pickup is always on.
/// </summary>
public sealed class QolCurrency(string dataFolder, Action<string> log) : IQolFeature
{
    public sealed record Choices(bool Enabled = false, int Radius = 60, double DelaySeconds = 2, bool Gold = true,
        bool Cards = true, bool Scarabs = true, bool Fragments = true, List<string>? Skip = null);

    // When each ground item near the player was first seen, for the pickup delay (the ground keeps no drop time).
    sealed class Seen
    {
        internal readonly Dictionary<uint, double> First = [];
        internal object? Instance;
        internal double PruneAt;
    }
    const int MaxRadius = 200;       // the game stops showing ground items a little further than this
    const int SightCells = 60;       // about a screen: drops this close get their timer when they land
    const double PruneSeconds = 5;   // how often timers of items gone from the ground are dropped

    public string Id => "currency";
    public string Name => "QOL Vacuum";
    public string Description => "Picks up the gold and currency around you by itself, and divination cards, scarabs and fragments if you want.";
    public bool Enabled => settings.Enabled;
    public string Hint => "";

    readonly ConditionalWeakTable<Player, Seen> seen = new();
    readonly object _gate = new();
    IModContext mod = null!;
    volatile Choices settings = new();

    string File_ => Path.Combine(dataFolder, "currency.json");

    public void Load(IModContext context)
    {
        mod = context;
        try { if (File.Exists(File_)) settings = Limited(JsonSerializer.Deserialize<Choices>(File.ReadAllText(File_)) ?? new()); }
        catch (Exception e) { log($"currency.json not read ({e.Message}): the defaults are used"); }
        GameEvents.AreaTick.Add(mod.Manifest.Id, GameEvents.Always(Tick));
        // The game picks up gold by itself within a small radius: this only makes that radius larger, never smaller.
        GameHooks.GoldAutoLootRadius.Add(mod.Manifest.Id, (_, radius) =>
            settings is { Enabled: true, Gold: true } s ? Math.Max(radius, s.Radius) : radius);
    }

    public void Dispose() { }

    public void Enable(bool on) { lock (_gate) Save(settings with { Enabled = on }); }

    void Save(Choices next)
    {
        Directory.CreateDirectory(dataFolder);
        File.WriteAllText(File_ + ".tmp", JsonSerializer.Serialize(next, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(File_ + ".tmp", File_, overwrite: true);
        settings = next;
    }

    static Choices Limited(Choices c) => c with
    {
        Radius = Math.Clamp(c.Radius, 0, MaxRadius),
        DelaySeconds = double.IsFinite(c.DelaySeconds) ? Math.Clamp(c.DelaySeconds, 0, 15) : 2,
        Skip = [.. (c.Skip ?? []).Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)],
    };

    public (int Status, JsonNode Json) Route(string method, string target, string body)
    {
        if (target == "/names") return (200, Names());
        if (target != "/options") return (404, new JsonObject { ["error"] = "not found" });
        if (method == "POST")
        {
            if (JsonNode.Parse(body) is not JsonObject o) return (400, new JsonObject { ["error"] = "not understood" });
            bool Flag(string name, bool now) => o[name] is JsonValue v && v.TryGetValue(out bool b) ? b : now;
            lock (_gate)
            {
                var c = settings;
                Save(Limited(c with
                {
                    Radius = o["radius"] is JsonValue r && r.TryGetValue(out int cells) ? cells : c.Radius,
                    DelaySeconds = o["delaySeconds"] is JsonValue d && d.TryGetValue(out double wait) ? wait : c.DelaySeconds,
                    Gold = Flag("gold", c.Gold), Cards = Flag("cards", c.Cards), Scarabs = Flag("scarabs", c.Scarabs),
                    Fragments = Flag("fragments", c.Fragments),
                    Skip = o["skip"] is JsonArray list ? [.. list.OfType<JsonValue>().Select(v => v.TryGetValue(out string? name) ? name : "")] : c.Skip,
                }));
            }
        }
        var now = settings;
        return (200, new JsonObject
        {
            ["radius"] = now.Radius, ["maxRadius"] = MaxRadius, ["delaySeconds"] = now.DelaySeconds, ["gold"] = now.Gold,
            ["cards"] = now.Cards, ["scarabs"] = now.Scarabs, ["fragments"] = now.Fragments, ["skip"] = new JsonArray([.. (now.Skip ?? []).Select(s => (JsonNode)s)]),
        });
    }

    /// <summary>Everything the aura can pick up, for the search box of "Never pick up".</summary>
    static JsonArray Names()
    {
        var all = new Choices();
        return new([.. Program.Items.All.Where(t => !string.IsNullOrWhiteSpace(t.Name) && !t.Name.StartsWith('[') && Wanted(t, all))
            .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => (JsonNode)new JsonObject
            {
                ["name"] = g.Key,
                ["kind"] = g.First() switch
                {
                    { Class: "StackableCurrency" } => "currency", { Class: "DivinationCard" } => "card",
                    var t when t.Id.Contains("/Scarabs/") => "scarab", _ => "fragment",
                },
            })]);
    }

    // Each ground item within sight gets the time it was first seen; an item is picked up only once that long ago, so drops
    // land, show their label and beam, and then go into the inventory. A new area starts over.
    Seen Stamp(Player player, IReadOnlyList<(uint Id, WorldItemObject Item)> nearby, double now)
    {
        var s = seen.GetValue(player, _ => new());
        lock (s)
        {
            if (!ReferenceEquals(s.Instance, player.Instance)) { s.First.Clear(); s.Instance = player.Instance; s.PruneAt = 0; }
            foreach (var (id, _) in nearby) s.First.TryAdd(id, now);
            if (now >= s.PruneAt)
            {
                var ground = player.Instance.Ground;
                foreach (uint gone in s.First.Keys.Where(k => ground.Get(k) is null).ToList()) s.First.Remove(gone);
                s.PruneAt = now + PruneSeconds;
            }
        }
        return s;
    }

    static bool SeenLongEnough(Seen s, uint id, double now, double delay)
    {
        lock (s) return s.First.TryGetValue(id, out double first) && now - first >= delay;
    }

    static bool Wanted(ItemCatalog.BaseType t, Choices c) => t.Quest is null
        && t.Class switch
        {
            "StackableCurrency" => true,
            "DivinationCard" => c.Cards,
            "MapFragment" => t.Id.Contains("/Scarabs/") ? c.Scarabs : c.Fragments,
            // Breachstones, Maven and other invitations, Reliquary Keys, Allflame Embers.
            "MiscMapItem" or "Breachstone" or "VaultKey" or "NecropolisPack" => c.Fragments,
            _ => false,
        }
        && !(c.Skip ?? []).Any(s => s.Equals(t.Name, StringComparison.OrdinalIgnoreCase) || s.Equals(t.Id, StringComparison.OrdinalIgnoreCase));

    bool Active(Player player) => mod.Lifetime.IsActive && Game.CurrentGameRules && !player.Closed && !player.LeavingArea
        && !player.Paused && player.Connection.PlayerSent && player.PlayerLife > 0 && !player.RageRetired
        && Program.ModulesFor(player).Contains("Game") && !Game.HardcoreProgressBlocked(player) && GameEvents.AllowsLoot(player);

    static bool InAreaFrame(Player player) => player.Area.Owned && player.Connection.WorldOutput.Started;

    async Task Tick(Player player, double seconds)
    {
        var c = settings;
        if (!c.Enabled || c.Radius == 0 || !Active(player)) return;
        double now = player.Clock.Elapsed.TotalSeconds;
        var at = player.Walk.Position(now);
        var items = Game.ItemsFor(player);
        // One scan: it reaches at least as far as sight, to start the drops' timers, and picks up within the radius.
        var nearby = player.Instance.Ground.Within(at.X, at.Y, Math.Max(c.Radius, SightCells), _ => true);
        var timers = Stamp(player, nearby, now);
        foreach (var (id, ground) in nearby)
        {
            if (Math.Sqrt(Math.Pow(ground.GridX - at.X, 2) + Math.Pow(ground.GridY - at.Y, 2)) > c.Radius) continue;
            if (ground.PlayerDropped || items.ByHash(ground.Item.TypeHash) is not { } type || !Wanted(type, c)) continue;
            if (!SeenLongEnough(timers, id, now, c.DelaySeconds)) continue;
            var (by, shared) = player.Instance.Ground.Origin(id);
            if (!shared && !ReferenceEquals(by, player)) continue;
            // As the game's gold auto-loot: inside the area's frame the removal is ordered after the item's create; outside
            // it, only an item this connection already has a create for.
            if (player.Connection.LockstepClient && !InAreaFrame(player) && !player.Connection.WorldOutput.Has(id)) continue;
            if (type.MaxStack > 1)
            {
                if (Game.TakeGroundStack(player, id, ground) is not { } pickup) continue;
                log($"picked up {type.Name} x{ground.Item.StackSize}");
                await Game.SendPickup(player, id, pickup);
            }
            else if (!await TakeSingle(player, id, ground)) continue;
            else log($"picked up {type.Name}");
            if (!Active(player)) return;
        }
    }

    // An item that doesn't stack goes into the first free cell of the main inventory, then of the expanded inventory when
    // the character has it; with no free cell it stays on the ground. An item the party loot allocation gives to another
    // player stays too.
    static async Task<bool> TakeSingle(Player player, uint id, WorldItemObject ground)
    {
        if (player.Instance.Ground.AllocatedToOther(id, player)) return false;
        var items = Game.ItemsOf(player);
        var shape = Game.ShapeOf(ground.Item) ?? new(1, 1, "");
        byte[] rows = Game.ExpandedInventoryGranted(player)
            ? [PlayerInventories.MainInventory, PlayerInventories.ExpandedInventory] : [PlayerInventories.MainInventory];
        InventoryItem placed;
        byte[] packet;
        uint inventory;
        using (Game.ProjectileMutation(player, advance: false, phase: "currency aura pickup"))
        {
            byte row = 0;
            (byte X, byte Y)? free = null;
            foreach (byte r in rows)
                if (items.FreeCell(r, shape.Width, shape.Height, Game.ShapeOf) is { } f) { row = r; free = f; break; }
            if (free is not { } cell) return false;
            if (player.Instance.Ground.Take(id, ground) is null) return false;
            placed = Game.KeepOnGroundIfNotSaved(player, ground,
                () => items.Put(row, new InventoryItem(items.NewItemId(), cell.X, cell.Y, ground.Item)), id);
            inventory = PlayerInventories.InventoryId(row);
            packet = InstanceItems.InventoryChange(inventory, items.NextRevision(row), [], [placed]);
        }
        await Game.SendWorldRemoval(player, id, $"0x02bd remove world item 0x{id:x} (currency aura)");
        await Program.Send(player, packet, $"0x00bf inventory {inventory}: add item {placed.Id} at ({placed.X}, {placed.Y})");
        return true;
    }
}
