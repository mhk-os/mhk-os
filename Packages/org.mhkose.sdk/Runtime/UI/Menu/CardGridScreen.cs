using System.Collections.Generic;
using System.Linq;
using MHK.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Filters content by game and previews the hovered or focused card. Picking a card goes on at once.
    /// Next picks the focused card, or the current choice or first card if the grid hasn't had focus yet.
    /// </summary>
    public abstract class CardGridScreen<T> : MenuScreen where T : ContentDefinition
    {
        [SerializeField, Tooltip("Game filter button (Templates/Chip.uxml).")]
        protected VisualTreeAsset chipTemplate;
        [SerializeField, Tooltip("Content card (Templates/PortraitCard.uxml or TrackCard.uxml).")]
        protected VisualTreeAsset cardTemplate;
        [SerializeField, Tooltip("Seconds between the cards' entry animations.")]
        protected float cardStep = 0.025f;
        [SerializeField, Tooltip("Entry animation delay of the first card, seconds.")]
        protected float cardFirst = 0.12f;
        [SerializeField, Tooltip("Scale the name pops from when the preview changes (1 = no pop).")]
        float infoPopScale = 1.03f;
        [SerializeField, Tooltip("Milliseconds after the pointer left a card before the info panel shows the focused card again. Moving straight onto the next card keeps the panel from flickering.")]
        int hoverRestoreMs = 120;

        const string AllGamesLabel = "All";
        const string CurrentClass = "current";
        const int InfoPopMs = 160;

        VisualElement grid, tabs, info, infoImage, current, alternatePreview;
        Label infoName, infoGame;
        IVisualElementScheduledItem restore;
        bool filterShown;
        // Hover changes the preview but not the card Next will pick.
        T resting, shown;

        /// <summary>Every item the page lists (before the game filter), in display order.</summary>
        protected abstract IEnumerable<T> Items { get; }

        protected abstract string CardTag(T item);

        protected abstract Texture2D CardImage(T item);

        /// <summary>Fills the info panel with <paramref name="item"/> (its name, game line and <c>info-image</c> are already set).</summary>
        protected abstract void Describe(T item);

        protected abstract void Pick(T item);

        /// <summary>Queries the page's own elements and prepares <see cref="Items"/> (runs before the grid is filled).</summary>
        protected abstract void BindPage();

        protected virtual bool IsSelected(T item) => false;

        /// <summary>Name of a source game in the filter chips and the info panel (the online lobby uses the short names).</summary>
        protected virtual string GameName(string game) => UiText.GameName(game);

        /// <summary>Game line of the info panel.</summary>
        protected virtual string InfoGame(T item) => GameName(item.SourceGame);

        /// <summary>After <see cref="Describe"/>: the info panel now shows <paramref name="item"/> (hovered or focused).</summary>
        protected virtual void OnShown(T item) { }

        protected virtual void OnCardSpawned(Button card, T item) { }

        /// <summary>The grid was emptied before it is filled again (first fill and every game filter change).</summary>
        protected virtual void OnGridCleared() { }

        /// <summary>The page offers its footer's Next (when the UXML has one).</summary>
        protected virtual bool OffersNext => true;

        protected override void Bind()
        {
            grid = Q<VisualElement>("card-grid");
            info = Q<VisualElement>("info-panel");
            tabs = Q<VisualElement>("tabs");
            infoName = Q<Label>("info-name");
            infoGame = Q<Label>("info-game");
            infoImage = Root.Q("info-image");
            alternatePreview = Root.Q("alternate-preview");
            resting = shown = null;
            current = null;
            BindPage();
            var empty = !Items.Any();
            ShowEmptyState(empty);
            var next = Root.Q<Button>("next");
            next?.SetVisible(!empty && OffersNext);
            if (empty)
            {
                FocusTarget = BindEmptyDownload() ?? Root.Q<Button>("back");
                Flow.SetShowcaseVisible(false);
                return;
            }
            if (next != null)
                next.clicked += () =>
                {
                    if (resting == null) return;
                    Click();
                    Pick(resting);
                };
            KeepFocusedInView(Q<ScrollView>("card-scroll"), grid);
            grid.RegisterCallback<NavigationMoveEvent>(OnGridNavigate);
            tabs.RegisterCallback<NavigationMoveEvent>(OnTabsNavigate);
            restore = grid.schedule.Execute(() => Show(resting));
            restore.Pause();
            FrameShowcaseIn(Root.Q("showcase-area"));
            FillGameTabs();
            FocusTarget = FillGrid();
        }

        protected override void Unbind()
        {
            base.Unbind();
            restore?.Pause();
            restore = null;
            Flow.FrameShowcase(null);
        }

        void ShowEmptyState(bool empty)
        {
            var line = Q<VisualElement>("empty");
            if (line.parent == null) return;
            foreach (var child in line.parent.Children()) child.SetVisible(empty ? child == line : child != line);
        }

        // The download of the built-in mods while they are missing, null when the page has none.
        Button BindEmptyDownload()
        {
            var download = Root.Q<Button>("empty-download");
            if (download == null) return null;
            var missing = ModSources.BaseGamesMissing;
            download.SetVisible(missing);
            if (!missing) return null;
            download.clicked += () =>
            {
                Click();
                ModsScreen.OpenModsSection(Flow);
            };
            return download;
        }

        void Show(T item)
        {
            if (item == shown) return;
            shown = item;
            info.SetVisible(item != null);
            alternatePreview?.SetVisible(item == null);
            if (item == null) return;
            infoName.text = item.DisplayName;
            infoName.tooltip = infoName.text;
            infoGame.text = InfoGame(item);
            infoGame.tooltip = infoGame.text;
            infoGame.SetVisible(!string.IsNullOrEmpty(infoGame.text));
            infoImage?.SetImage(CardImage(item));
            Describe(item);
            OnShown(item);
            if (Settings.graphics.animateUi && infoPopScale != 1f) UiAnim.Pop(infoName, infoPopScale, InfoPopMs);
        }

        void OnCardFocused(T item, VisualElement card)
        {
            restore.Pause();
            resting = item;
            SetCurrent(card);
            Show(item);
        }

        void SetCurrent(VisualElement card)
        {
            if (card == current) return;
            current?.RemoveFromClassList(CurrentClass);
            current = card;
            current?.AddToClassList(CurrentClass);
        }

        protected void BindPreview(Button card, T item)
        {
            card.userData = item;
            card.RegisterCallback<FocusInEvent>(_ => OnCardFocused(item, card));
            card.RegisterCallback<PointerEnterEvent>(_ => OnCardHovered(item));
            card.RegisterCallback<PointerLeaveEvent>(_ => restore.ExecuteLater(hoverRestoreMs));
        }

        void OnCardHovered(T item)
        {
            restore.Pause();
            Show(item);
        }

        // Arrows and the stick move by grid index (CardGridNavigation). Up from the first row goes to the game filter,
        // down from the last row to the footer and right from the end of a row to the turntable area's button. Other
        // moves out of the grid keep the focus (the panel would jump to an arbitrary card).
        void OnGridNavigate(NavigationMoveEvent e)
        {
            if (e.target is not VisualElement card || card.parent != grid) return;
            if (e.direction == NavigationMoveEvent.Direction.Right && ShowcaseButton != null && CardGridNavigation.EndsRow(grid, card))
            {
                CardGridNavigation.Move(e, ShowcaseButton);
                return;
            }
            var target = CardGridNavigation.Target(grid, card, e.direction);
            if (target == null && e.direction == NavigationMoveEvent.Direction.Up && filterShown && tabs.childCount > 0)
                target = tabs.Q(className: "selected") ?? tabs[0];
            if (target == null && e.direction == NavigationMoveEvent.Direction.Down) target = FooterButton;
            CardGridNavigation.Move(e, target);
        }

        void OnTabsNavigate(NavigationMoveEvent e)
        {
            if (e.direction != NavigationMoveEvent.Direction.Down || grid.childCount == 0) return;
            CardGridNavigation.Move(e, grid.Q(className: "selected") ?? grid[0]);
        }

        // The player's filter when this page lists that game, else null (all).
        string GameFilter => filterShown && Items.Any(i => i.SourceGame == Selection.gameFilter) ? Selection.gameFilter : null;

        void FillGameTabs()
        {
            var games = Items.Select(i => i.SourceGame).Where(g => !string.IsNullOrEmpty(g)).Distinct().ToList();
            filterShown = games.Count > 1;
            tabs.SetVisible(filterShown);
            if (!filterShown)
            {
                tabs.Clear();
                return;
            }
            var filters = new List<string> { null };
            filters.AddRange(games);
            var labels = filters.Select(f => f == null ? AllGamesLabel : GameName(f)).ToList();
            ChipGroup.Fill(tabs, chipTemplate, labels, filters.IndexOf(GameFilter), index =>
            {
                Click();
                Selection.gameFilter = filters[index];
                FocusLater(FillGrid());
            });
        }

        VisualElement FillGrid()
        {
            grid.Clear();
            current = null;
            OnGridCleared();
            var filter = GameFilter;
            T first = null, selectedItem = null;
            VisualElement selected = null;
            foreach (var item in Items)
            {
                if (filter != null && item.SourceGame != filter) continue;
                var card = SpawnCard(item);
                if (card == null) break;
                if (first == null) first = item;
                if (IsSelected(item))
                {
                    card.AddToClassList("selected");
                    selected = card;
                    selectedItem = item;
                }
                OnCardSpawned(card, item);
            }
            if (Settings.graphics.animateUi) UiAnim.Stagger(grid, cardStep, cardFirst, "pop", maxSteps: 6);
            resting = selectedItem != null ? selectedItem : first;
            var restingCard = selected ?? (grid.childCount > 0 && first != null ? CardOf(first) : null);
            SetCurrent(restingCard);
            Show(resting);
            return selected ?? (grid.childCount > 0 ? grid[0] : null);
        }

        // The card spawned for item (cards keep their item in userData).
        VisualElement CardOf(T item)
        {
            foreach (var card in grid.Children())
                if (card.userData is T cardItem && cardItem == item) return card;
            return null;
        }

        Button SpawnCard(T item)
        {
            var card = UiTree.Spawn<Button>(cardTemplate, grid);
            if (card == null) return null;
            card.Q("card-image")?.SetImage(CardImage(item));
            card.SetText("card-title", item.DisplayName);
            var tag = card.Q<Label>("card-tag");
            if (tag != null)
            {
                var text = CardTag(item);
                tag.text = text;
                tag.SetVisible(!string.IsNullOrEmpty(text));
            }
            card.clicked += () =>
            {
                Click();
                Pick(item);
            };
            BindPreview(card, item);
            return card;
        }
    }

    internal static class SelectionScroll
    {
        public static void ReachFrom(VisualElement grid, ScrollView details)
        {
            var bar = details.verticalScroller;
            grid.RegisterCallback<NavigationMoveEvent>(e =>
            {
                if (e.direction == NavigationMoveEvent.Direction.Right && e.target == grid[grid.childCount - 1]
                    && bar.highValue > 0 && bar.slider.layout.height > 0)
                    CardGridNavigation.Move(e, bar.slider);
            }, TrickleDown.TrickleDown);
            bar.RegisterCallback<NavigationMoveEvent>(e =>
            {
                if (e.direction == NavigationMoveEvent.Direction.Left) CardGridNavigation.Move(e, grid[grid.childCount - 1]);
            }, TrickleDown.TrickleDown);
        }
    }
}
