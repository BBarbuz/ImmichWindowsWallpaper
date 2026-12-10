using System.Globalization;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper.Ui;

/// <summary>
/// ALB-1: ulubione i lista albumów (własne i udostępnione) z liczbą zdjęć i miniaturą okładki.
/// Wspólna dla kreatora i zakładki „Albumy”. Spacja zaznacza album, strzałki przesuwają.
/// </summary>
internal sealed class AlbumPicker : UserControl
{
    private const int ThumbnailSize = 40;

    private readonly CheckBox _favorites = new() { Text = Strings.AlbumsFavorites, AutoSize = true, Margin = new Padding(3, 3, 3, 6) };
    private readonly ListView _list = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        CheckBoxes = true,
        FullRowSelect = true,
        MultiSelect = false,
        HideSelection = false,
        HeaderStyle = ColumnHeaderStyle.Nonclickable,
    };

    private readonly ImageList _images = new() { ColorDepth = ColorDepth.Depth32Bit };
    private bool _updating;

    public AlbumPicker()
    {
        AutoScaleMode = AutoScaleMode.Inherit;
        _list.AccessibleName = Strings.AlbumsListName;
        _list.Columns.Add(Strings.AlbumsColumnName, 260);
        _list.Columns.Add(Strings.AlbumsColumnPhotos, 80, HorizontalAlignment.Right);
        _list.Columns.Add(Strings.AlbumsColumnOwner, 140);
        _list.SmallImageList = _images;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty, Padding = Padding.Empty };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(_favorites, 0, 0);
        layout.Controls.Add(_list, 0, 1);
        Controls.Add(layout);

        _favorites.CheckedChanged += (_, _) => RaiseChanged();
        _list.ItemChecked += (_, _) => RaiseChanged();
    }

    /// <summary>Zmiana zaznaczenia przez użytkownika (nie przy wypełnianiu listy).</summary>
    public event EventHandler? SelectionChanged;

    public bool IncludeFavorites => _favorites.Checked;

    public IReadOnlyList<string> SelectedAlbumIds =>
        [.. _list.CheckedItems.Cast<ListViewItem>().Select(i => ((ImmichAlbum)i.Tag!).Id)];

    public int AlbumCount => _list.Items.Count;

    public void SetAlbums(IReadOnlyList<ImmichAlbum> albums, IReadOnlyCollection<string> selected, bool favorites)
    {
        ArgumentNullException.ThrowIfNull(albums);
        ArgumentNullException.ThrowIfNull(selected);
        _updating = true;
        try
        {
            _images.ImageSize = new Size(LogicalToDeviceUnits(ThumbnailSize), LogicalToDeviceUnits(ThumbnailSize));
            _images.Images.Clear();
            _favorites.Checked = favorites;
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var album in albums)
            {
                var owner = album.Shared ? album.OwnerName ?? Strings.AlbumsShared : string.Empty;
                var item = new ListViewItem([album.Name, album.AssetCount.ToString("N0", CultureInfo.CurrentCulture), owner])
                {
                    Tag = album,
                    Checked = selected.Contains(album.Id, StringComparer.OrdinalIgnoreCase),
                };
                _list.Items.Add(item);
            }

            _list.EndUpdate();
            if (_list.Items.Count > 0)
            {
                _list.Items[0].Focused = true;
            }
        }
        finally
        {
            _updating = false;
        }
    }

    /// <summary>Ładuje okładki po kolei w tle; każda pojawia się od razu po pobraniu.</summary>
    public async Task LoadCoversAsync(Func<ImmichAlbum, CancellationToken, Task<string?>> getCover, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(getCover);
        var size = _images.ImageSize.Width;
        foreach (var item in _list.Items.Cast<ListViewItem>().ToList())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var album = (ImmichAlbum)item.Tag!;
            var path = await getCover(album, cancellationToken).ConfigureAwait(true);
            if (path is null || IsDisposed)
            {
                continue;
            }

            var thumbnail = await Task.Run(() => UiKit.LoadSquareThumbnail(path, size), cancellationToken).ConfigureAwait(true);
            if (thumbnail is null || IsDisposed || item.ListView is null)
            {
                thumbnail?.Dispose();
                continue;
            }

            _images.Images.Add(album.Id, thumbnail);
            item.ImageKey = album.Id;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _images.Dispose();
        }

        base.Dispose(disposing);
    }

    private void RaiseChanged()
    {
        if (!_updating)
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
