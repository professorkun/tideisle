using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

public partial class MainWindow
{
    private sealed class StickyNotice
    {
        public required Views.NotificationStack.Item Item { get; init; }
        public Action? Open { get; init; }
    }

    private readonly List<StickyNotice> _stickyNotices = [];
    private StickyNotice? _stickyCurrent;
    private bool _stickyOnMain, _stickyOnSide, _syncingSticky;
    private Views.SideToast? _stickySideToast;

    private void AddStickyNotice(string glyph, string title, string? text, Action? onClick, Brush? badge, Color? glow)
    {
        StickyNotice note = null!;
        var item = new Views.NotificationStack.Item(glyph, badge, title, text, DateTime.Now,
            () => CompleteStickyNotice(note, invokeOpen: true));
        note = new StickyNotice { Item = item, Open = onClick };
        HomeMissed.Add(item);
        _stickyNotices.Add(note);
        Log.Write($"sticky notice: queued ({_stickyNotices.Count})");
        if (_stickyCurrent != null) return;
        _stickyCurrent = note;
        Character.Cheer();
        MenuBuddy.Cheer();
        SyncStickyPresentation();
    }

    private void OnHomeMissedDismissed(Views.NotificationStack.Item item)
    {
        if (_stickyNotices.FirstOrDefault(note => ReferenceEquals(note.Item, item)) is { } note)
            CompleteStickyNotice(note, invokeOpen: false);
    }

    private void CompleteStickyNotice(StickyNotice note, bool invokeOpen)
    {
        if (!_stickyNotices.Remove(note)) return;
        if (!ReferenceEquals(note, _stickyCurrent))
        {
            HomeMissed.Forget(note.Item);
            if (invokeOpen) InvokeStickyAction(note);
            return;
        }

        bool wasMain = _stickyOnMain;
        _stickyCurrent = null;
        Log.Write($"sticky notice: dismissed, remaining {_stickyNotices.Count}");
        _stickyOnMain = false;
        HideStickySide();
        HomeMissed.Forget(note.Item);
        if (wasMain && _mode == Mode.Toast) SetMode(Mode.Compact);
        if (invokeOpen) InvokeStickyAction(note);
        _stickyCurrent = _stickyNotices.FirstOrDefault();
        SyncStickyPresentation();
    }

    private static void InvokeStickyAction(StickyNotice note)
    {
        try { note.Open?.Invoke(); }
        catch (Exception ex) { Log.Write("sticky notice: open: " + ex.GetType().Name + ": " + ex.Message); }
    }

    private void OnModeChangedForSticky() => SyncStickyPresentation();

    private void SyncStickyPresentation()
    {
        if (_syncingSticky) return;
        _syncingSticky = true;
        try
        {
            var note = _stickyCurrent;
            if (note == null)
            {
                if (_stickyOnMain) _stickyOnMain = false;
                HideStickySide();
                return;
            }
            if (_hidden || _mode == Mode.Claude)
            {
                if (_stickyOnMain) _stickyOnMain = false;
                return;
            }
            if (_mode == Mode.Expanded)
            {
                if (_stickyOnMain) _stickyOnMain = false;
                ShowStickySide(note);
                return;
            }
            HideStickySide();
            if (_mode is Mode.Compact or Mode.Toast && !_stickyOnMain) ShowStickyOnMain(note);
        }
        finally { _syncingSticky = false; }
    }

    private void ShowStickyOnMain(StickyNotice note)
    {
        var item = note.Item;
        Log.Write("sticky notice: shown on main");
        _stickyOnMain = true;
        _toastKept = item;
        _toastAction = () => CompleteStickyNotice(note, invokeOpen: true);
        ToastIcon.Text = item.Glyph;
        ToastTitle.Text = item.Title;
        ToastText.Text = item.Body ?? "";
        ToastText.Visibility = string.IsNullOrEmpty(item.Body) ? Visibility.Collapsed : Visibility.Visible;
        if (item.Badge != null) ToastBadge.Background = item.Badge;
        else ToastBadge.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "ChipBg");
        var glow = item.Badge is SolidColorBrush sb ? sb.Color : Color.FromRgb(0x0A, 0x84, 0xFF);
        Character.Cheer();
        MenuBuddy.Cheer();
        PulseGlow(glow);
        if (_mode == Mode.Compact) DropIn();
        if (_mode != Mode.Toast) SetMode(Mode.Toast);
        _toastTimer.Stop();
    }

    private void ShowStickySide(StickyNotice note)
    {
        if (_stickyOnSide || _mode != Mode.Expanded || !IsLoaded || PresentationSource.FromVisual(Island) == null) return;
        _stickySideToast ??= new Views.SideToast { HideFromCapture = HideFromCapture };
        var tl = Island.PointToScreen(new Point(0, 0));
        var br = Island.PointToScreen(new Point(Island.ActualWidth, Island.ActualHeight));
        _stickyOnSide = true;
        Log.Write("sticky notice: shown beside expanded island");
        var item = note.Item;
        _stickySideToast.Show(new Rect(tl, br), item.Glyph, item.Badge, item.Title, item.Body,
            () => CompleteStickyNotice(note, invokeOpen: true), ms: 0, under: true, sticky: true);
    }

    private void HideStickySide()
    {
        if (!_stickyOnSide) return;
        _stickyOnSide = false;
        Log.Write("sticky notice: side hidden");
        _stickySideToast?.Hide(animate: true);
    }
}
