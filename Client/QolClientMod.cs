using System.Diagnostics;
using System.Globalization;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace LocalExile.Mods.Qol.Client;

/// <summary>The shortcut chosen on the page (same record in Server/ScoreKey.cs). Key: a Windows virtual-key code, or 0 for
/// Mouse: 1 left, 2 right, 3 middle, 4 and 5 the side buttons.</summary>
public sealed record QolScoreKey(bool On, bool Ctrl, bool Shift, bool Alt, int Key, int Mouse, bool ShowHudButton = true);

/// <summary>The client half of QOL: the shortcut (Ctrl + left click until the server says otherwise) on an item (inventory,
/// worn gear or stash) sends "/score (inventory id) (item id)"; the server half answers with the item's score. The key or
/// the click still reaches the game.</summary>
public sealed class QolClientMod : IClientMod
{
    IClientContext? _ctx;
    QolScoreKey _key = new(true, true, false, false, 0, 1);
    bool _unloading;

    // Native HUD quick button, using the game's own Button. The 140-wide left-hand button keeps its
    // left edge at 328.4, so this one shares its top (1348.6) and height (36) and sits 8 units to
    // the right of its new right edge (468.4).
    const float HudButtonWidth = 124f;
    const float HudButtonHeight = 36f;
    const float HudButtonCentreX = 0.2103f;
    const float HudButtonCentreY = 0.8541f;
    const string HudButtonText = "QOL 模组";
    const string HudButtonTextColour = "rgb( 253, 192, 118 )";
    IUiWindow? _hudWindow;
    IUiControl? _hudFrame;
    IButton? _hudButton;
    ILabel? _hudLabel;
    IDisposable? _hudFileReg;
    string _hudRootId = string.Empty;
    nint _hudNativeHandle;
    int _hudUiSequence;
    float _hudUiRetryDelay;
    float _hudLayoutWidth = -1f;
    float _hudLayoutHeight = -1f;
    long _hudClickTicks;

    // Stash / Inventory copies of the same button, attached directly to that panel with
    // CreateWindowInto + Visible + Clicked (qol upstream pattern). No HUD child reordering.
    sealed class PanelButton
    {
        public GamePanel Panel;
        public nint PanelHandle;
        public IUiWindow? Window;
        public IUiControl? Frame;
        public IButton? Button;
        public ILabel? Label;
        public IDisposable? FileReg;
        public float X = float.NaN, Y = float.NaN;
    }
    readonly Dictionary<GamePanel, PanelButton> _panelButtons = new();
    static readonly GamePanel[] PanelButtonPanels = [GamePanel.Stash, GamePanel.Inventory];
    const GamePanel PanelButtonOtherBlockers = GamePanel.EscapeMenu | GamePanel.Vendor
        | GamePanel.VendorBuy | GamePanel.VendorSell | GamePanel.PlayerTrade | GamePanel.TradeStash
        | GamePanel.GuildStash | GamePanel.TradeMarket | GamePanel.CurrencyExchange | GamePanel.NpcDialogue;
    int _panelUiSequence;
    float _panelUiRetryDelay;

    public void Load(IClientContext context)
    {
        _ctx = context;
        _unloading = false;
        context.TrackDisposable(context.Game.Input.OnMouse(OnMouse, priority: 5, allowWhenTextInputFocused: false));
        context.TrackDisposable(context.Game.Input.OnKey(OnKey, priority: 5, allowWhenTextInputFocused: false));
        context.TrackDisposable(context.Net.OnGameThread<QolScoreKey>(key =>
        {
            if (key == _key) return;
            _key = key;
            context.Logger.Info($"qolhub: shortcut is now {key}");
        }));
        context.Game.Frame += OnFrame;
        context.Logger.Info("qolhub: ready, Ctrl + left click on an item shows its score");
    }

    public void Unload()
    {
        _unloading = true;
        CloseHudButton();
        ClosePanelButtons();
        if (_ctx is { } context) context.Game.Frame -= OnFrame;
        _ctx = null;
    }

    void OnFrame(float deltaSeconds)
    {
        if (_unloading || _ctx is not { } context) return;
        if (!_key.ShowHudButton)
        {
            HideHudButton();
            HidePanelButtons();
            return;
        }
        if (_hudUiRetryDelay > 0f) _hudUiRetryDelay -= deltaSeconds;
        if (_panelUiRetryDelay > 0f) _panelUiRetryDelay -= deltaSeconds;

        if (!context.Game.Screens.IsInGame)
        {
            HideHudButton();
            HidePanelButtons();
            return;
        }

        IUiControl? hud = null;
        try { hud = context.Game.Screens.GetPanelControl(GamePanel.Hud); } catch { }
        if (hud is null || hud.NativeHandle == 0)
        {
            HideHudButton();
            HidePanelButtons();
            return;
        }

        if (_hudNativeHandle != 0 && _hudNativeHandle != hud.NativeHandle)
        {
            CloseHudButton();
            ClosePanelButtons();
        }
        _hudNativeHandle = hud.NativeHandle;

        if (_hudFrame is null)
        {
            CloseHudButton();
            _hudNativeHandle = hud.NativeHandle;
            if (_hudUiRetryDelay > 0f) return;
            if (!CreateHudButton(context, hud))
            {
                _hudUiRetryDelay = 2f;
                return;
            }
        }

        UiRect screen = hud.Rect;
        if (_hudLayoutWidth != screen.Width || _hudLayoutHeight != screen.Height)
            LayoutHudButton(screen);

        try
        {
            if (_hudFrame is not null && !_hudFrame.Visible) _hudFrame.Visible = true;
        }
        catch (Exception e)
        {
            context.Logger.Warn($"qolhub: HUD button visibility failed: {e.Message}");
            CloseHudButton();
            _hudUiRetryDelay = 2f;
        }
        UpdatePanelButtons(context, hud, screen);
    }

    void HidePanelButtons(GamePanel panel)
    {
        if (!_panelButtons.TryGetValue(panel, out PanelButton? set)) return;
        try { if (set.Frame is { Visible: true } frame) frame.Visible = false; } catch { }
    }

    void HidePanelButtons()
    {
        foreach (GamePanel panel in PanelButtonPanels) HidePanelButtons(panel);
    }

    void ClosePanelButtons(GamePanel panel)
    {
        if (!_panelButtons.Remove(panel, out PanelButton? set)) return;
        try { if (set.Button is not null) set.Button.Clicked -= OnHudButtonClicked; } catch { }
        try { set.Window?.Close(); } catch { }
        try { set.FileReg?.Dispose(); } catch { }
    }

    void ClosePanelButtons()
    {
        foreach (GamePanel panel in PanelButtonPanels) ClosePanelButtons(panel);
        _panelButtons.Clear();
        _panelUiRetryDelay = 0f;
    }

    static void PositionPanelButton(IUiWindow? window, UiRect panelRect, float absLeft, float absTop,
        ref float lastX, ref float lastY)
    {
        if (window is null) return;
        // Panel-attached frames use panel-local coordinates measured from the panel's centre.
        float x = absLeft - panelRect.X - (panelRect.Width - HudButtonWidth) * 0.5f;
        float y = absTop - panelRect.Y - (panelRect.Height - HudButtonHeight) * 0.5f;
        if (float.IsNaN(lastX) || MathF.Abs(lastX - x) > 0.5f || MathF.Abs(lastY - y) > 0.5f)
        {
            window.SetPosition(x, y);
            lastX = x;
            lastY = y;
        }
    }

    bool CreatePanelButton(IClientContext context, IUiControl panel, PanelButton set)
    {
        int seq = ++_panelUiSequence;
        string panelTag = set.Panel.ToString().ToLowerInvariant();
        string rootId = $"qolhub_panel_{panelTag}_{seq}";
        string virtualPath = $"Metadata/UI/Mods/QolHub/PanelQuick_{seq}.ui";
        IDisposable? fileReg = null;
        IUiWindow? window = null;
        try
        {
            fileReg = context.Game.Files.RegisterVirtualTextFile(virtualPath, BuildHudButtonUi(rootId), priority: 60);
            window = context.Game.Ui.CreateWindowInto(panel, virtualPath, rootId);
            IButton? button = window is { IsOpen: true } ? window.Find<IButton>("qolhub_hud_button") : null;
            ILabel? label = window is { IsOpen: true } ? window.Find<ILabel>("qolhub_hud_label") : null;
            IUiControl? frame = window is { IsOpen: true }
                ? (window.Find<IUiControl>(rootId) ?? window as IUiControl)
                : null;
            if (window is null || window.NativeHandle == 0 || !window.IsOpen
                || button is null || label is null || frame is null)
            {
                context.Logger.Warn($"qolhub: could not create the {panelTag} HUD button copy");
                try { window?.Close(); } catch { }
                try { fileReg?.Dispose(); } catch { }
                return false;
            }
            frame.Visible = false; // position and show from UpdatePanelButtons; never flash at (0,0)
            label.Text = HudButtonText;
            label.ForegroundColor = HudButtonTextColour;
            button.Clicked += OnHudButtonClicked;
            set.Window = window;
            set.Frame = frame;
            set.Button = button;
            set.Label = label;
            set.FileReg = fileReg;
            return true;
        }
        catch (Exception e)
        {
            context.Logger.Warn($"qolhub: {set.Panel} HUD button copy failed: {e.Message}");
            try { window?.Close(); } catch { }
            try { fileReg?.Dispose(); } catch { }
            return false;
        }
    }

    PanelButton? GetOrCreatePanelButton(IClientContext context, GamePanel panelId, IUiControl panel)
    {
        if (_panelButtons.TryGetValue(panelId, out PanelButton? existing))
        {
            if (existing.PanelHandle == panel.NativeHandle) return existing;
            ClosePanelButtons(panelId);
        }
        if (_panelUiRetryDelay > 0f) return null;
        PanelButton set = new() { Panel = panelId, PanelHandle = panel.NativeHandle };
        if (!CreatePanelButton(context, panel, set))
        {
            _panelUiRetryDelay = 2f;
            return null;
        }
        _panelButtons[panelId] = set;
        context.Logger.Info($"qolhub: {panelId} HUD button copy created");
        return set;
    }

    void UpdatePanelButtons(IClientContext context, IUiControl hud, UiRect hudRect)
    {
        if (hud.NativeHandle == 0 || hudRect.Width <= 0f || hudRect.Height <= 0f
            || (context.Game.Screens.ActivePanels & PanelButtonOtherBlockers) != 0)
        {
            HidePanelButtons();
            return;
        }

        float absLeft = hudRect.X + hudRect.Width * HudButtonCentreX - HudButtonWidth * 0.5f;
        float absTop = hudRect.Y + hudRect.Height * HudButtonCentreY - HudButtonHeight * 0.5f;

        foreach (GamePanel panelId in PanelButtonPanels)
        {
            bool isOpen = false;
            try { isOpen = context.Game.Screens.IsPanelOpen(panelId); } catch { }
            IUiControl? panel = null;
            if (isOpen) { try { panel = context.Game.Screens.GetPanelControl(panelId); } catch { } }
            if (!isOpen || panel is null || panel.NativeHandle == 0 || !panel.Visible)
            {
                HidePanelButtons(panelId);
                continue;
            }
            UiRect rect;
            try { rect = panel.Rect; } catch { rect = default; }
            if (rect.Width <= 100f || rect.Height <= 100f)
            {
                HidePanelButtons(panelId);
                continue;
            }
            PanelButton? set = GetOrCreatePanelButton(context, panelId, panel);
            if (set is null)
            {
                HidePanelButtons(panelId);
                continue;
            }
            try
            {
                PositionPanelButton(set.Window, rect, absLeft, absTop, ref set.X, ref set.Y);
                if (set.Frame is not null && !set.Frame.Visible) set.Frame.Visible = true;
            }
            catch (Exception e)
            {
                context.Logger.Warn($"qolhub: {panelId} HUD button copy visibility failed: {e.Message}");
                ClosePanelButtons(panelId);
                _panelUiRetryDelay = 2f;
            }
        }
    }

    void HideHudButton()
    {
        try { if (_hudFrame is { Visible: true } frame) frame.Visible = false; } catch { }
    }

    void CloseHudButton()
    {
        try { if (_hudButton is not null) _hudButton.Clicked -= OnHudButtonClicked; } catch { }
        try { _hudFrame?.Destroy(); } catch { }
        _hudFrame = null;
        _hudWindow = null;
        _hudButton = null;
        _hudLabel = null;
        try { _hudFileReg?.Dispose(); } catch { }
        _hudFileReg = null;
        _hudRootId = string.Empty;
        _hudNativeHandle = 0;
        _hudLayoutWidth = -1f;
        _hudLayoutHeight = -1f;
    }

    bool CreateHudButton(IClientContext context, IUiControl hud)
    {
        try
        {
            int sequence = ++_hudUiSequence;
            string rootId = $"qolhub_hud_root_{sequence}";
            string virtualPath = $"Metadata/UI/Mods/QolHub/QuickOpen_{sequence}.ui";
            _hudFileReg = context.Game.Files.RegisterVirtualTextFile(virtualPath, BuildHudButtonUi(rootId), priority: 60);
            _hudWindow = context.Game.Ui.CreateWindowInto(hud, virtualPath, rootId);
            _hudButton = _hudWindow is { IsOpen: true } ? _hudWindow.Find<IButton>("qolhub_hud_button") : null;
            _hudLabel = _hudWindow is { IsOpen: true } ? _hudWindow.Find<ILabel>("qolhub_hud_label") : null;
            _hudFrame = _hudWindow is { IsOpen: true } ? (_hudWindow.Find<IUiControl>(rootId) ?? _hudWindow as IUiControl) : null;
            if (_hudWindow is null || _hudWindow.NativeHandle == 0 || !_hudWindow.IsOpen || _hudButton is null || _hudLabel is null || _hudFrame is null)
            {
                context.Logger.Warn("qolhub: could not create the native HUD button");
                CloseHudButton();
                return false;
            }
            _hudRootId = rootId;
            _hudLabel.Text = HudButtonText;
            _hudLabel.ForegroundColor = HudButtonTextColour;
            _hudButton.Clicked += OnHudButtonClicked;
            _hudNativeHandle = hud.NativeHandle;
            context.Logger.Info("qolhub: native HUD button created");
            return true;
        }
        catch (Exception e)
        {
            context.Logger.Warn($"qolhub: native HUD button failed: {e.Message}");
            CloseHudButton();
            return false;
        }
    }

    static string BuildHudButtonUi(string rootId)
    {
        string w = HudButtonWidth.ToString(CultureInfo.InvariantCulture);
        string h = HudButtonHeight.ToString(CultureInfo.InvariantCulture);
        return $"""
            // QOL HUD quick button (native game Button, the same primitive as the Shop button)
            <DEFINITIONS>
            begin Frame
                id = {rootId};
                size = {w}, {h};
                visible = true;
                mouse_enabled = true;
                begin Button
                    id = qolhub_hud_button;
                    location = 0, 0;
                    size = {w}, {h};
                    text = "";
                    begin Label
                        id = qolhub_hud_label;
                        location = 0, 0;
                        size = {w}, {h};
                        auto_size = false;
                        text_align = MiddleCentre;
                        font = Fonts.SmallNormalSC;
                        foreground_colour = {HudButtonTextColour};
                        text = "";
                    end
                end
            end
            """;
    }

    void LayoutHudButton(UiRect screen)
    {
        if (_hudFrame is null) return;
        try
        {
            float centreX = screen.X + screen.Width * HudButtonCentreX;
            float centreY = screen.Y + screen.Height * HudButtonCentreY;
            float left = centreX - HudButtonWidth * 0.5f;
            float top = centreY - HudButtonHeight * 0.5f;
            _hudFrame.MoveTo(left, top);
            _hudLayoutWidth = screen.Width;
            _hudLayoutHeight = screen.Height;
        }
        catch (Exception e)
        {
            if (_ctx is { } context)
                context.Logger.Warn($"qolhub: HUD button layout failed: {e.Message}");
        }
    }

    void OnHudButtonClicked()
    {
        if (_unloading || _ctx is not { } context || !context.Game.Screens.IsInGame) return;
        long now = Stopwatch.GetTimestamp();
        if (now - _hudClickTicks < Stopwatch.Frequency / 3) return;
        _hudClickTicks = now;
        context.Logger.Info("qolhub: HUD button clicked");
        context.Game.Chat.SendLine("/qolmod");
    }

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
