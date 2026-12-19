using System.Globalization;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace LocalExile.Mods.Qol.Client;

/// <summary>The shortcut chosen on the page (same record in Server/ScoreKey.cs). Key: a Windows virtual-key code, or 0 for
/// Mouse: 1 left, 2 right, 3 middle, 4 and 5 the side buttons.</summary>
public sealed record QolScoreKey(bool On, bool Ctrl, bool Shift, bool Alt, int Key, int Mouse);

/// <summary>The client half of QOL: the shortcut (Ctrl + left click until the server says otherwise) on an item (inventory,
/// worn gear or stash) sends "/score (inventory id) (item id)"; the server half answers with the item's score. The key or
/// the click still reaches the game.</summary>
public sealed class QolClientMod : IClientMod
{
    IClientContext? _ctx;
    QolScoreKey _key = new(true, true, false, false, 0, 1);

    public void Load(IClientContext context)
    {
        _ctx = context;
        context.TrackDisposable(context.Game.Input.OnMouse(OnMouse, priority: 5, allowWhenTextInputFocused: false));
        context.TrackDisposable(context.Game.Input.OnKey(OnKey, priority: 5, allowWhenTextInputFocused: false));
        context.TrackDisposable(context.Net.OnGameThread<QolScoreKey>(key =>
        {
            if (key == _key) return;
            _key = key;
            context.Logger.Info($"qolhub: shortcut is now {key}");
        }));
        context.Logger.Info("qolhub: ready, Ctrl + left click on an item shows its score");
    }

    public void Unload() => _ctx = null;

    void OnMouse(MouseEventArgs e)
    {
        if (e.Kind != InputEventKind.Down || _key.Mouse == 0) return;
        int button = e.Button switch
        {
            MouseButton.Left => 1, MouseButton.Right => 2, MouseButton.Middle => 3, MouseButton.X1 => 4, MouseButton.X2 => 5, _ => 0,
        };
        if (button == _key.Mouse && Held(e.Modifiers)) Score();
    }

    void OnKey(KeyEventArgs e)
    {
        if (e.IsDown && !e.IsRepeat && _key.Key != 0 && e.VirtualKey == _key.Key && Held(e.Modifiers)) Score();
    }

    /// <summary>Exactly the chosen modifiers: "G" does not answer to Ctrl + G.</summary>
    bool Held(KeyModifiers now) =>
        ((now & KeyModifiers.Control) != 0) == _key.Ctrl && ((now & KeyModifiers.Shift) != 0) == _key.Shift && ((now & KeyModifiers.Alt) != 0) == _key.Alt;

    void Score()
    {
        // Stackable items (currency, cards) never have a score.
        if (!_key.On || _ctx is not { } c || c.Game.Hover.RefreshHoveredItem() is not { ItemId: not 0 } item || item.MaxStackSize > 1) return;
        c.Game.Chat.SendLine(string.Create(CultureInfo.InvariantCulture, $"/score {item.InventoryId} {item.ItemId}"));
    }
}
