using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using Microsoft.Win32;

namespace DynamicIsland;

/// <summary>The character gallery: four default cards, user-added presets/custom pictures, and "+ Add character".</summary>
public partial class MainWindow
{
    private const string AddCharacterTag = "__add_character__";

    private void RebuildCharacterGallery()
    {
        CharacterGallery.Children.Clear();
        _previewCharacters.Clear();
        foreach (string id in CharacterCatalog.BaseIds) AddCharacterCard(id, CharacterName(id), removable: false);
        foreach (string id in _settings.AddedCharacters.Where(CharacterCatalog.IsExtraPreset).Distinct(StringComparer.OrdinalIgnoreCase))
            AddCharacterCard(id, CharacterName(id), removable: true);
        foreach (var entry in CustomCharacters.All()) AddCharacterCard(entry.Id, entry.Name, removable: true);
        AddAddCharacterCard();
        HighlightCharacter();
    }

    private static string CharacterName(string id)
    {
        foreach (var (candidate, name) in Views.CharacterView.All)
            if (string.Equals(candidate, id, StringComparison.OrdinalIgnoreCase)) return name;
        return id;
    }

    private void AddCharacterCard(string id, string name, bool removable)
    {
        var preview = new Views.CharacterView { Placeholder = true, Kind = id, LayoutTransform = new ScaleTransform(1.5, 1.5), HorizontalAlignment = HorizontalAlignment.Center };
        _previewCharacters.Add(preview);
        var stack = new StackPanel();
        stack.Children.Add(new Border { Height = 40, Child = preview });
        stack.Children.Add(new TextBlock { Text = name, FontSize = 11, Width = 112, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) });

        var card = new Border
        {
            Width = 126, Padding = new Thickness(6, 8, 6, 8), Margin = new Thickness(0, 0, 8, 8),
            CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1.5), Cursor = Cursors.Hand, Child = stack, Tag = id,
        };
        card.SetResourceReference(Border.BackgroundProperty, "ChipBg");
        card.MouseLeftButtonUp += (_, _) =>
        {
            if (_justDragged) return;
            _settings.Character = id;
            _settings.Save();
            Character.Kind = id;
            preview.Cheer();
            SetupAura(); // Claude Code lights the island orange
            HighlightCharacter();
        };
        if (removable)
        {
            var item = new MenuItem { Header = L.T("Убрать персонажа") };
            item.Click += (_, _) => RemoveCharacter(id);
            card.ContextMenu = new ContextMenu { Items = { item } };
            card.ToolTip = L.T("Убрать персонажа");
        }
        CharacterGallery.Children.Add(card);
    }

    private void AddAddCharacterCard()
    {
        var plus = new TextBlock { Text = "+", FontSize = 28, FontWeight = FontWeights.Light, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        plus.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        var label = new TextBlock { Text = L.T("Добавить персонажа"), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        var stack = new StackPanel { Children = { new Border { Height = 40, Child = plus }, label } };
        var card = new Border
        {
            Width = 126, Padding = new Thickness(6, 8, 6, 8), Margin = new Thickness(0, 0, 8, 8),
            CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1.5), Cursor = Cursors.Hand, Child = stack,
            Tag = AddCharacterTag, Background = Brushes.Transparent,
        };
        card.SetResourceReference(Border.BorderBrushProperty, "Fg3");
        card.MouseEnter += (_, _) => card.SetResourceReference(Border.BorderBrushProperty, "Accent");
        card.MouseLeave += (_, _) => { if (!ReferenceEquals(card.Tag, AddCharacterTag)) return; card.SetResourceReference(Border.BorderBrushProperty, "Fg3"); };
        card.MouseLeftButtonUp += (_, _) => { if (!_justDragged) OpenAddCharacterDialog(); };
        CharacterGallery.Children.Add(card);
    }

    private void HighlightCharacter()
    {
        foreach (Border card in CharacterGallery.Children)
        {
            if ((card.Tag as string) == AddCharacterTag) { card.SetResourceReference(Border.BorderBrushProperty, "Fg3"); continue; }
            if ((string)card.Tag == _settings.Character) card.SetResourceReference(Border.BorderBrushProperty, "Accent");
            else card.BorderBrush = Brushes.Transparent;
        }
    }

    private void SelectCharacter(string id)
    {
        _settings.Character = id;
        _settings.Save();
        Character.Kind = id;
        SetupAura();
    }

    private void RemoveCharacter(string id)
    {
        if (CharacterCatalog.IsBase(id)) return;
        if (CustomCharacters.IsCustom(id)) CustomCharacters.Delete(id);
        else _settings.AddedCharacters.RemoveAll(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase));
        if (string.Equals(_settings.Character, id, StringComparison.OrdinalIgnoreCase))
        {
            _settings.Character = "dafeiyu";
            Character.Kind = "dafeiyu";
            SetupAura();
        }
        _settings.Save();
        RebuildCharacterGallery();
    }

    private void OpenAddCharacterDialog()
    {
        var dialog = new Window
        {
            Title = L.T("Добавить персонажа"), Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 720, Height = 560, MinWidth = 560, MinHeight = 400, ResizeMode = ResizeMode.CanResize, ShowInTaskbar = false,
            Background = TryFindResource("IslandBg") as Brush ?? new SolidColorBrush(Color.FromRgb(0x12, 0x12, 0x14)),
            Foreground = TryFindResource("Fg") as Brush ?? Brushes.White,
        };

        var root = new DockPanel { Margin = new Thickness(20) };
        var header = new StackPanel();
        header.Children.Add(new TextBlock { Text = L.T("Добавить персонажа"), FontSize = 20, FontWeight = FontWeights.SemiBold });
        var hint = new TextBlock
        {
            Text = L.T("Выберите встроенного персонажа или добавьте свою картинку или GIF"), FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Opacity = 0.75,
        };
        header.Children.Add(hint);
        var import = new Button
        {
            Content = L.T("Своя картинка или GIF…"), Padding = new Thickness(14, 7, 14, 7),
            Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand,
        };
        try { import.Style = (Style)FindResource("GhostPill"); } catch { /* fallback button style */ }
        import.Click += (_, _) => ImportCustomCharacter(dialog);
        header.Children.Add(import);
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        var wrap = new WrapPanel();
        foreach (var (id, name) in Views.CharacterView.All)
        {
            if (CharacterCatalog.IsBase(id) || _settings.AddedCharacters.Contains(id, StringComparer.OrdinalIgnoreCase)) continue;
            var preview = new Views.CharacterView { Placeholder = true, Kind = id, LayoutTransform = new ScaleTransform(1.5, 1.5), HorizontalAlignment = HorizontalAlignment.Center };
            var stack = new StackPanel();
            stack.Children.Add(new Border { Height = 40, Child = preview });
            stack.Children.Add(new TextBlock { Text = name, FontSize = 11, Width = 108, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) });
            var card = new Border
            {
                Width = 122, Padding = new Thickness(6, 8, 6, 8), Margin = new Thickness(0, 0, 8, 8),
                CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1.5), BorderBrush = Brushes.Transparent,
                Cursor = Cursors.Hand, Child = stack, Tag = id,
            };
            card.SetResourceReference(Border.BackgroundProperty, "ChipBg");
            card.MouseEnter += (_, _) => card.SetResourceReference(Border.BorderBrushProperty, "Accent");
            card.MouseLeave += (_, _) => card.BorderBrush = Brushes.Transparent;
            string chosen = id;
            card.MouseLeftButtonUp += (_, _) =>
            {
                if (!_settings.AddedCharacters.Contains(chosen, StringComparer.OrdinalIgnoreCase)) _settings.AddedCharacters.Add(chosen);
                SelectCharacter(chosen);
                RebuildCharacterGallery();
                dialog.Close();
            };
            wrap.Children.Add(card);
        }
        var scroll = new ScrollViewer { Content = wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 16, 0, 0) };
        root.Children.Add(scroll);
        dialog.Content = root;
        dialog.ShowDialog();
    }

    private void ImportCustomCharacter(Window dialog)
    {
        var picker = new OpenFileDialog
        {
            Title = L.T("Своя картинка или GIF…"),
            Filter = "PNG, GIF, JPG, BMP, WebP|*.png;*.gif;*.jpg;*.jpeg;*.bmp;*.webp",
            CheckFileExists = true, Multiselect = false,
        };
        if (picker.ShowDialog(dialog) != true) return;
        try
        {
            string id = CustomCharacters.Import(picker.FileName);
            SelectCharacter(id);
            RebuildCharacterGallery();
            dialog.Close();
            ShowToast("\uE73E", L.T("Добавить персонажа"), CustomCharacters.NameOf(id));
        }
        catch (Exception e)
        {
            MessageBox.Show(dialog, e.Message, L.T("Не удалось добавить персонажа"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
