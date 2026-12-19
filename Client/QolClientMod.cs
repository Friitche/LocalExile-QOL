using System.Globalization;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace LocalExile.Mods.Qol.Client;

/// <summary>The client half of QOL: Ctrl + left click on an item (inventory, worn gear or stash) sends
/// "/score (inventory id) (item id)"; the server half answers with the item's score. The click still reaches the game.</summary>
public sealed class QolClientMod : IClientMod
{
    IClientContext? _ctx;

    public void Load(IClientContext context)
    {
        _ctx = context;
        context.TrackDisposable(context.Game.Input.OnMouse(OnMouse, priority: 5, allowWhenTextInputFocused: false));
        context.Logger.Info("qolhub: Ctrl + left click on an item shows its score");
    }

    public void Unload() => _ctx = null;

    void OnMouse(MouseEventArgs e)
    {
        if (_ctx is not { } c || e.Kind != InputEventKind.Down || e.Button != MouseButton.Left) return;
        if ((e.Modifiers & (KeyModifiers.Control | KeyModifiers.Alt)) != KeyModifiers.Control) return;
        // Stackable items (currency, cards) never have a score.
        if (c.Game.Hover.RefreshHoveredItem() is not { ItemId: not 0 } item || item.MaxStackSize > 1) return;
        c.Game.Chat.SendLine(string.Create(CultureInfo.InvariantCulture, $"/score {item.InventoryId} {item.ItemId}"));
    }
}
