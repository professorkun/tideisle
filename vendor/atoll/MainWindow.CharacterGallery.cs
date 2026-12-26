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
        AddCharacterPanel.Visibility = Visibility.Collapsed;
        CharacterGallery.Visibility = Visibility.Visible;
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
        card.MouseLeftButtonUp += (_, _) => { if (!_justDragged) ShowAddCharacterView(); };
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

    private void ShowAddCharacterView()
    {
        CharacterGallery.Visibility = Visibility.Collapsed;
        AddCharacterPanel.Visibility = Visibility.Visible;
        AddCharacterTitle.Text = L.T("Добавить персонажа");
        AddCharacterExit.Content = L.T("Выход");
        AddCharacterHint.Text = L.T("Выберите встроенного персонажа или добавьте свою картинку или GIF");
        AddCharacterImport.Content = L.T("Своя картинка или GIF…");
        AddCharacterEmpty.Text = L.T("Все встроенные персонажи уже добавлены");
        RefreshAddCharacterChoices();
    }

    private void AddCharacterExit_Click(object sender, RoutedEventArgs e) => RebuildCharacterGallery();

    private void AddCharacterImport_Click(object sender, RoutedEventArgs e) => ImportCustomCharacter();

    private void RefreshAddCharacterChoices()
    {
        AddCharacterList.Children.Clear();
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
                RefreshAddCharacterChoices();
            };
            AddCharacterList.Children.Add(card);
        }
        AddCharacterEmpty.Visibility = AddCharacterList.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ImportCustomCharacter()
    {
        var picker = new OpenFileDialog
        {
            Title = L.T("Своя картинка или GIF…"),
            Filter = "PNG, GIF, JPG, BMP, WebP|*.png;*.gif;*.jpg;*.jpeg;*.bmp;*.webp",
            CheckFileExists = true, Multiselect = false,
        };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            string id = CustomCharacters.Import(picker.FileName);
            SelectCharacter(id);
            ShowToast("\uE73E", L.T("Добавить персонажа"), CustomCharacters.NameOf(id));
        }
        catch (Exception e)
        {
            MessageBox.Show(this, e.Message, L.T("Не удалось добавить персонажа"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
