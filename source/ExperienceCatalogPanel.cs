using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private const int FavoritesPageSize = 10;
        private WrapPanel experienceCards, favoriteCards;
        private TextBlock experienceHeading, experienceStatus;
        private TextBlock favoriteStatus;
        private Expander favoriteSection;
        private Button favoritePrevious, favoriteNext;
        private long selectedExperience;
        private PublicServerWindow serverWindow;
        internal Func<string, string, CancellationToken, Task<PublicServerScan>> PreviewServerLookup { get; set; }
        internal Func<string, string> PreviewServerJoin { get; set; }
        private int favoritePage;
        private CancellationTokenSource experienceRequest, favoriteRequest;
        private readonly Dictionary<long, BitmapSource> experienceIcons = new Dictionary<long, BitmapSource>();

        private StackPanel BuildExperienceCatalog()
        {
            var panel = new StackPanel { Name = "ExperienceCatalog" };
            var query = Input("ExperienceSearchInput");
            query.MaxLength = 4096;
            query.ToolTip = "名称、游戏 ID 或 Roblox 链接";
            AutomationProperties.SetName(query, L10n.T("游戏名称"));
            var search = Button("搜索游戏", false, "SearchExperiences");
            search.Margin = new Thickness(8, 0, 8, 0);
            var popular = Button("热门游戏", false, "ShowPopularExperiences");
            var row = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(query);
            Grid.SetColumn(search, 1); row.Children.Add(search);
            Grid.SetColumn(popular, 2); row.Children.Add(popular);
            var searchLabel = Small("名称、游戏 ID 或 Roblox 链接", 12);
            searchLabel.Margin = new Thickness(0, 0, 0, 6);
            panel.Children.Add(searchLabel);
            panel.Children.Add(row);
            panel.Children.Add(BuildExperienceFavorites());

            experienceHeading = Label("热门游戏");
            experienceHeading.Margin = new Thickness(0, 0, 0, 8);
            panel.Children.Add(experienceHeading);
            experienceCards = new WrapPanel { Name = "ExperienceCards" };
            panel.Children.Add(experienceCards);
            experienceStatus = Small("", 12);
            experienceStatus.Name = "ExperienceCatalogStatus";
            experienceStatus.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk");
            panel.Children.Add(experienceStatus);

            search.Click += async delegate { await LoadExperienceCatalogAsync(query.Text.Trim()); };
            popular.Click += async delegate { query.Clear(); await LoadExperienceCatalogAsync(""); };
            query.KeyDown += async delegate(object sender, KeyEventArgs args) {
                if (args.Key != Key.Enter) return;
                args.Handled = true;
                await LoadExperienceCatalogAsync(query.Text.Trim());
            };
            bool opened = false;
            panel.IsVisibleChanged += async delegate {
                if (!panel.IsVisible || opened || Program.Verification) return;
                opened = true;
                await LoadExperienceCatalogAsync("");
            };
            Closed += delegate {
                if (experienceRequest != null) experienceRequest.Cancel();
                if (favoriteRequest != null) favoriteRequest.Cancel();
            };
            return panel;
        }

        private void OpenExperienceServers(PublicExperience game)
        {
            if (closing || closeAnimating) return;
            if (serverWindow != null) { serverWindow.Activate(); return; }
            if (Program.Verification && PreviewServerLookup == null) return;
            selectedExperience = game.UniverseId;
            UpdateExperienceSelection();
            string place = game.PlaceId.ToString(CultureInfo.InvariantCulture);
            BitmapSource cover;
            experienceIcons.TryGetValue(game.UniverseId, out cover);
            var popup = new PublicServerWindow(this, game, cover, savedPreferences.PublicServerRegion,
                savedPreferences.PreferLowPing && savedPreferences.GameInput == place,
                PreviewServerLookup ?? bestService.SearchRegionAsync, PreviewServerJoin ?? NativeLauncher.StartGame,
                region => SaveGeneral(prefs => prefs.PublicServerRegion = region),
                enabled => SaveGeneral(prefs => { prefs.PreferLowPing = enabled; if (enabled) prefs.GameInput = place; }));
            popup.Closed += delegate {
                serverWindow = null;
                selectedExperience = 0;
                UpdateExperienceSelection();
            };
            serverWindow = popup;
            popup.Show();
        }

        private Expander BuildExperienceFavorites()
        {
            var content = new StackPanel();
            favoriteCards = new WrapPanel { Name = "FavoriteExperienceCards" };
            favoriteStatus = Small("", 12);
            favoriteStatus.Name = "FavoriteExperienceStatus";
            content.Children.Add(favoriteCards);
            content.Children.Add(favoriteStatus);
            favoritePrevious = Button("上一页", false, "PreviousFavoriteGames");
            favoriteNext = Button("下一页", false, "NextFavoriteGames");
            favoritePrevious.Margin = new Thickness(0, 0, 8, 0);
            content.Children.Add(Actions(favoritePrevious, favoriteNext));
            favoritePrevious.Click += async delegate { favoritePage--; await RefreshFavoritesAsync(); };
            favoriteNext.Click += async delegate { favoritePage++; await RefreshFavoritesAsync(); };
            favoriteSection = new LocalizedExpander {
                Name = "FavoriteExperiences", Header = "收藏夹", Content = content,
                Margin = new Thickness(0, 0, 0, 16)
            };
            favoriteSection.Expanded += async delegate { await RefreshFavoritesAsync(); };
            favoriteSection.Collapsed += delegate { if (favoriteRequest != null) favoriteRequest.Cancel(); };
            return favoriteSection;
        }

        private async Task RefreshFavoritesAsync()
        {
            if (favoriteRequest != null) favoriteRequest.Cancel();
            if (!favoriteSection.IsExpanded || savedPreferences == null || closing) return;
            var favorites = savedPreferences.FavoriteExperiences;
            int lastPage = Math.Max(0, (favorites.Length - 1) / FavoritesPageSize);
            favoritePage = Math.Max(0, Math.Min(favoritePage, lastPage));
            var games = favorites.Skip(favoritePage * FavoritesPageSize).Take(FavoritesPageSize).Select(game => game.Card()).ToArray();
            favoritePrevious.Visibility = favoriteNext.Visibility = lastPage == 0 ? Visibility.Collapsed : Visibility.Visible;
            favoritePrevious.IsEnabled = favoritePage > 0; favoriteNext.IsEnabled = favoritePage < lastPage;
            favoriteStatus.Text = games.Length == 0 ? "悬停游戏卡片并点击星标，即可添加收藏。" : "";
            var art = RenderExperienceCards(favoriteCards, games, true);
            UpdateExperienceSelection();
            if (games.Length == 0 || Program.Verification) return;
            var operation = new CancellationTokenSource();
            favoriteRequest = operation;
            try { await PopulateIconsAsync(games, art, operation.Token); }
            catch (OperationCanceledException) { }
            catch (Exception error) { if (!ExperienceCatalog.RequestFailed(error)) throw; }
            finally
            {
                if (favoriteRequest == operation) favoriteRequest = null;
                operation.Dispose();
            }
        }

        private async Task LoadExperienceCatalogAsync(string query)
        {
            if (experienceRequest != null) experienceRequest.Cancel();
            var operation = new CancellationTokenSource();
            experienceRequest = operation;
            bool popular = query.Length == 0;
            experienceHeading.Text = popular ? "热门游戏" : "游戏搜索结果";
            experienceCards.Children.Clear();
            experienceStatus.Text = "正在读取 Roblox 游戏列表…";
            try
            {
                var games = await Task.Run(() => ExperienceCatalog.Fetch(query, operation.Token), operation.Token);
                if (operation.IsCancellationRequested || closing) return;
                var art = ShowExperienceCards(games);
                await PopulateIconsAsync(games, art, operation.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (!ExperienceCatalog.RequestFailed(error)) throw;
                if (!closing && !operation.IsCancellationRequested && experienceCards.Children.Count == 0)
                    experienceStatus.Text = "暂时无法读取 Roblox 游戏列表，请检查搜索内容后重试。";
            }
            finally
            {
                if (experienceRequest == operation) experienceRequest = null;
                operation.Dispose();
            }
        }

        private async Task PopulateIconsAsync(PublicExperience[] games, Dictionary<long, Border> art, CancellationToken token)
        {
            var missing = games.Where(game => !experienceIcons.ContainsKey(game.UniverseId)).ToArray();
            if (missing.Length == 0) return;
            var icons = await Task.Run(() => ExperienceCatalog.FetchIcons(missing, token), token);
            token.ThrowIfCancellationRequested();
            using (var slots = new SemaphoreSlim(4))
                await Task.WhenAll(icons.Select(item => LoadExperienceIconAsync(item.Key, art[item.Key], item.Value, slots, token)));
        }

        private async Task LoadExperienceIconAsync(long universe, Border art, Uri address, SemaphoreSlim slots, CancellationToken token)
        {
            await slots.WaitAsync(token);
            try
            {
                var image = await Task.Run(() => ExperienceCatalog.ReadIcon(address, token), token);
                if (token.IsCancellationRequested || closing) return;
                if (experienceIcons.Count >= 48 && !experienceIcons.ContainsKey(universe)) experienceIcons.Remove(experienceIcons.Keys.First());
                experienceIcons[universe] = image;
                SetExperienceIcon(art, image);
            }
            catch (Exception error) { if (!ExperienceCatalog.RequestFailed(error)) throw; }
            finally { slots.Release(); }
        }

        private static void SetExperienceIcon(Border art, BitmapSource image)
        {
            art.Child = null;
            art.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        }

        internal Dictionary<long, Border> ShowExperienceCards(PublicExperience[] games)
        {
            var art = RenderExperienceCards(experienceCards, games, false);
            UpdateExperienceSelection();
            experienceStatus.Text = games.Length == 0 ? "没有找到游戏。试试其他名称，或直接填写游戏 ID。" : "";
            return art;
        }

        private Dictionary<long, Border> RenderExperienceCards(WrapPanel panel, PublicExperience[] games, bool favorites)
        {
            panel.Children.Clear();
            string prefix = favorites ? "FavoriteExperience" : "Experience";
            var art = new Dictionary<long, Border>();
            foreach (var game in games)
            {
                var name = new TextBlock {
                    Text = game.Name, TextTrimming = TextTrimming.CharacterEllipsis,
                    FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 7, 0, 2)
                };
                var count = Small(game.Players >= 0 ? game.Players.ToString("N0", CultureInfo.CurrentCulture) + " 人在线" : "在线人数暂无", 11);
                count.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk");
                var empty = Small("暂无封面", 11);
                empty.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk");
                empty.HorizontalAlignment = HorizontalAlignment.Center; empty.VerticalAlignment = VerticalAlignment.Center;
                var cover = new Border { Height = 100, CornerRadius = new CornerRadius(9), Child = empty };
                cover.SetResourceReference(Border.BackgroundProperty, "PanelHover");
                BitmapSource cached;
                if (experienceIcons.TryGetValue(game.UniverseId, out cached)) SetExperienceIcon(cover, cached);
                var body = new StackPanel { Width = 100 };
                body.Children.Add(cover); body.Children.Add(name);
                if (!favorites) body.Children.Add(count);
                string id = game.UniverseId.ToString(CultureInfo.InvariantCulture);
                var card = Button("", false, prefix + "Card" + id);
                card.Content = body; card.Height = Double.NaN; card.Padding = new Thickness(7);
                card.ToolTip = game.Name;
                AutomationProperties.SetName(card, game.Name);
                card.Tag = game.PlaceId.ToString(CultureInfo.InvariantCulture);
                card.Click += delegate { OpenExperienceServers(game); };
                var cell = new Grid { Margin = new Thickness(0, 0, 9, 9), Tag = game.UniverseId };
                cell.Children.Add(card);
                AddFavoriteStar(cell, game, prefix + "Star" + id);
                panel.Children.Add(cell);
                art[game.UniverseId] = cover;
            }
            return art;
        }

        private void AddFavoriteStar(Grid cell, PublicExperience game, string name)
        {
            var star = new Path {
                Data = Geometry.Parse("M8,0.8 L10.2,5.2 L15.2,5.9 L11.6,9.4 L12.5,14.4 L8,12 L3.5,14.4 L4.4,9.4 L0.8,5.9 L5.8,5.2 Z"),
                Width = 16, Height = 16, Stretch = Stretch.Uniform, StrokeThickness = 1.15,
                StrokeLineJoin = PenLineJoin.Round, RenderTransformOrigin = new Point(.5, .5)
            };
            var scale = new ScaleTransform(1, 1);
            star.RenderTransform = scale;
            var button = Button("", false, name);
            button.Content = star; button.Width = 32; button.Height = 32; button.MinHeight = 0;
            button.Padding = new Thickness(0);
            button.Margin = new Thickness(0, 12, 12, 0);
            button.HorizontalAlignment = HorizontalAlignment.Right; button.VerticalAlignment = VerticalAlignment.Top;
            button.Background = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255));
            button.BorderBrush = new SolidColorBrush(Color.FromArgb(75, 20, 23, 29));
            button.Tag = new Action<bool>(animate => {
                bool saved = savedPreferences != null && savedPreferences.FavoriteExperiences.Any(item => item.UniverseId == game.UniverseId);
                bool show = saved || cell.IsMouseOver || cell.IsKeyboardFocusWithin;
                var ink = saved ? Color.FromRgb(247, 183, 35) : Colors.Transparent;
                var previous = star.Fill as SolidColorBrush;
                star.Fill = new SolidColorBrush(ink);
                star.Stroke = new SolidColorBrush(saved ? Color.FromRgb(129, 76, 10) : Color.FromRgb(26, 29, 35));
                string label = saved ? "取消收藏" : "收藏游戏";
                button.ToolTip = label;
                AutomationProperties.SetName(button, L10n.T(label) + " · " + game.Name);
                button.IsHitTestVisible = show;
                double opacity = button.Opacity;
                button.BeginAnimation(OpacityProperty, null);
                button.Opacity = show ? 1d : 0d;
                if (CanAnimate && Math.Abs(opacity - button.Opacity) > .01)
                    button.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, button.Opacity, TimeSpan.FromMilliseconds(145)) { FillBehavior = FillBehavior.Stop });
                if (animate && CanAnimate) {
                    ((SolidColorBrush)star.Fill).BeginAnimation(SolidColorBrush.ColorProperty,
                        new ColorAnimation(previous == null ? Colors.Transparent : previous.Color, ink, TimeSpan.FromMilliseconds(140)) { FillBehavior = FillBehavior.Stop });
                    var pulse = new DoubleAnimation(1, 1.18, TimeSpan.FromMilliseconds(85)) { AutoReverse = true, FillBehavior = FillBehavior.Stop };
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
                }
            });
            var update = (Action<bool>)button.Tag;
            button.Opacity = 0; update(false);
            cell.MouseEnter += delegate { update(false); };
            cell.MouseLeave += delegate { update(false); };
            cell.IsKeyboardFocusWithinChanged += delegate { update(false); };
            button.Click += async delegate {
                try {
                    FavoriteExperience[] committed = null;
                    SaveGeneral(prefs => {
                        if (committed == null) {
                            var existing = prefs.FavoriteExperiences;
                            committed = existing.Any(item => item.UniverseId == game.UniverseId)
                                ? existing.Where(item => item.UniverseId != game.UniverseId).ToArray()
                                : new[] { new FavoriteExperience { UniverseId = game.UniverseId, PlaceId = game.PlaceId, Name = game.Name } }.Concat(existing).ToArray();
                        }
                        prefs.FavoriteExperiences = committed;
                    });
                }
                catch (Exception error) { SetSettingsStatus("收藏保存失败：" + error.Message); return; }
                RefreshFavoriteStars(game.UniverseId);
                await RefreshFavoritesAsync();
            };
            cell.Children.Add(button);
        }

        private void RefreshFavoriteStars(long game)
        {
            foreach (Grid cell in experienceCards.Children)
                if ((long)cell.Tag == game) ((Action<bool>)((Button)cell.Children[1]).Tag)(true);
        }

        private void UpdateExperienceSelection()
        {
            foreach (Grid cell in experienceCards.Children.Cast<Grid>().Concat(favoriteCards.Children.Cast<Grid>()))
            {
                var card = (Button)cell.Children[0];
                bool active = (long)cell.Tag == selectedExperience;
                card.SetResourceReference(Control.BackgroundProperty, active ? "PanelSelected" : "PanelInput");
                card.SetResourceReference(Control.BorderBrushProperty, active ? "PanelPrimary" : "PanelLine");
            }
        }
    }
}
