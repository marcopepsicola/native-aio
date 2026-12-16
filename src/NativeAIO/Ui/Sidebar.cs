// AIOSFlix TV: barra di navigazione in alto, a "pillole", come la nuova interfaccia TV di Netflix
// (al posto della colonna di iconi a sinistra di Native AIO). Stessa logica di prima:
// - in alto a sinistra il profilo (OK apre "Chi guarda?"), poi Cerca (icona), poi le sezioni con il
//   nome scritto, Impostazioni (icona) in fondo a destra;
// - ci si entra con Su dalla prima riga di uno schermo, o con Sinistra dal bordo sinistro;
//   Sinistra/Destra si muovono, Giù o Indietro escono;
// - sezione in corso: pillola grigia; voce selezionata: pillola bianca, testo scuro.
// - la barra è sempre visibile in cima alla home, come Netflix; sugli altri schermi compare
//   solo con il focus, per non coprire i loro comandi in alto.
using System;
using System.Collections.Generic;
using Tizen.NUI;
using Tizen.NUI.BaseComponents;
using NativeAIO.Core;
using NativeAIO.Screens;
using Size = Tizen.NUI.Size;

namespace NativeAIO.Ui
{
    class Sidebar
    {
        const int H = 56, TopY = 36, IconSize = 30, Pad = 28, GapX = 12, BarH = 170;
        const float TextSize = 20;

        class Entry
        {
            public string Section, TextKey, Icon;
            public Func<Screen> Make; // null : l'accueil
            public bool Hidden; // section absente (TV en direct sans chaînes)
            public bool IconOnly;
            public int X, W;
            public View Box;
            public ImageView Light, Dark;
            public TextLabel Label;
        }

        readonly Navigator nav;
        readonly List<Entry> entries = new List<Entry>();
        View ring, avatar, tip, shade;
        TextLabel initial, tipLabel;
        ImageView photo;
        string current, userShown, photoUrl;
        int focus;
        Func<string> message;
        Screen owner;

        public View View { get; } = new View { Size = new Size(1920, BarH) };
        public bool Focused { get; private set; }

        public Sidebar(Navigator nav)
        {
            this.nav = nav;
            View.Hide();

            // Sfumatura scura dietro la barra, per leggerla sopra qualsiasi immagine.
            shade = new View { Size = new Size(1920, BarH), BackgroundColor = new Color(0f, 0f, 0f, 0.85f) };
            View.Add(shade);

            ring = Theme.RoundRing(H);
            ring.Position = new Position(Theme.Margin - Theme.RingOut, TopY - Theme.RingOut);
            ring.Hide();
            View.Add(ring);
            avatar = new View { Position = new Position(Theme.Margin, TopY), Size = new Size(H, H), BackgroundColor = Theme.Accent }.Rounded(H / 2);
            initial = new TextLabel
            {
                Size = new Size(H, H),
                PointSize = Theme.SizeBody,
                TextColor = Theme.OnAccent,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            avatar.Add(initial);
            View.Add(avatar);
            entries.Add(new Entry { Section = "profile" });

            Add("search", "nav_search", "nav.search", () => new SearchScreen(), true);
            Add("home", "nav_home", "nav.home", null, false);
            Add("discover", "nav_compass", "nav.discover", () => new DiscoverScreen(), false);
            Add("favorites", "nav_heart", "nav.favorites", () => new FavoritesScreen(), false);
            Add("history", "nav_history", "nav.history", () => new HistoryScreen(), false);
            Add("live", "nav_tv", "nav.live", () => new LiveScreen(), false);
            Add("calendar", "nav_calendar", "nav.calendar", () => new CalendarScreen(), false);
            Add("settings", "nav_cog", "nav.settings", () => new SettingsScreen(), true);
            Layout();

            tip = new View { Size = new Size(200, 44), BackgroundColor = Theme.Panel }.Rounded(Theme.RadiusLarge);
            tipLabel = new TextLabel { Size = new Size(200, 44), PointSize = Theme.SizeBody, TextColor = Color.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            tip.Add(tipLabel);
            tip.Hide();
            View.Add(tip);
        }

        void Add(string section, string icon, string textKey, Func<Screen> make, bool iconOnly)
        {
            var e = new Entry { Section = section, TextKey = textKey, Icon = icon, Make = make, IconOnly = iconOnly };
            e.Box = new View { PositionY = TopY, Size = new Size(H, H) }.Rounded(H / 2);
            if (iconOnly)
            {
                int o = (H - IconSize) / 2;
                e.Light = new ImageView { Position = new Position(o, o), Size = new Size(IconSize, IconSize), ResourceUrl = Theme.IconPath(icon) };
                e.Dark = new ImageView { Position = new Position(o, o), Size = new Size(IconSize, IconSize), ResourceUrl = Theme.IconPath(icon + "_dark") };
                e.Dark.Hide();
                e.Box.Add(e.Light);
                e.Box.Add(e.Dark);
            }
            else
            {
                e.Label = new TextLabel
                {
                    PointSize = TextSize,
                    TextColor = Color.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                e.Box.Add(e.Label);
            }
            View.Add(e.Box);
            entries.Add(e);
        }

        // Larghezza di una pillola con il testo: stimata (12 px per carattere a 20 pt) + margini.
        static int TextWidth(string text) => Pad * 2 + text.Length * 12;

        public void Sync(Screen top)
        {
            string s = top?.SidebarSection;
            if (Focused) Leave();
            message = null;
            if (s == null) { View.Hide(); return; }
            // Sempre visibile sulla home; sugli altri schermi (che hanno i loro comandi in alto)
            // compare solo quando ha il focus, per non coprirli.
            if (s == "home") { View.Show(); View.RaiseToTop(); } else View.Hide();
            current = s;
            if (userShown != Session.UserId) { ShowUser(); CheckLive(); }
            else if (liveShown != LiveTv.Shown) Layout();
            ApplyTheme();
            Paint();
        }

        bool liveShown;

        async void CheckLive()
        {
            Layout();
            try { if (!await LiveTv.Check()) return; }
            catch (Exception) { return; }
            if (Focused) Leave();
            Layout();
            Paint();
        }

        // Pillole una accanto all'altra dopo il profilo; Impostazioni in fondo a destra.
        void Layout()
        {
            int x = Theme.Margin + H + 32;
            foreach (Entry e in entries)
            {
                if (e.Box == null) continue;
                if (e.Section == "live") e.Hidden = !(liveShown = LiveTv.Shown);
                if (e.Hidden) { e.Box.Hide(); continue; }
                e.Box.Show();
                if (e.Label != null)
                {
                    e.Label.Text = Lang.T(e.TextKey);
                    e.W = TextWidth(e.Label.Text);
                }
                else e.W = H;
                e.Box.Size = new Size(e.W, H);
                if (e.Label != null) e.Label.Size = new Size(e.W, H);
                if (e.Section == "settings") { e.X = 1920 - Theme.Margin - H; e.Box.PositionX = e.X; continue; }
                e.X = x;
                e.Box.PositionX = x;
                x += e.W + GapX;
            }
        }

        async void ShowUser()
        {
            userShown = Session.UserId;
            string name = Session.UserName ?? "";
            initial.Text = name.Length > 0 ? name.Substring(0, 1).ToUpperInvariant() : "?";
            if (photo != null) { photo.Unparent(); photo.Dispose(); photo = null; photoUrl = null; }
            string url = null;
            try { url = Accounts.Avatar(await Accounts.Users()); }
            catch (Exception) { }
            if (url == null || userShown != Session.UserId || url == photoUrl) return;
            photoUrl = url;
            photo = new ImageView { Size = new Size(H, H), ResourceUrl = url }.Rounded(H / 2);
            avatar.Add(photo);
        }

        public void ApplyTheme()
        {
            avatar.BackgroundColor = Theme.Accent;
            initial.TextColor = Theme.OnAccent;
        }

        public void ApplyTexts()
        {
            Layout();
            if (Focused) { Paint(); ShowTip(); }
        }

        // Su dalla prima riga, o Sinistra dal bordo: la barra prende il focus, sulla sezione in corso.
        public bool Enter()
        {
            Screen top = nav.Top;
            if (top?.SidebarSection == null || Focused) return false;
            focus = Math.Max(0, entries.FindIndex(e => e.Section == current));
            Focused = true;
            owner = top;
            message = null;
            View.Show();
            View.RaiseToTop();
            Paint();
            ShowTip();
            top.OnSidebar(true);
            return true;
        }

        public void Leave()
        {
            Focused = false;
            tip.Hide();
            if (current != "home") View.Hide();
            Paint();
            Screen o = owner;
            owner = null;
            if (o != null && !o.Closed) o.OnSidebar(false);
        }

        public bool OnKey(string key)
        {
            switch (key)
            {
                case "Left": return Move(-1);
                case "Right": return Move(1);
                case "Down": Leave(); return true;
                case "Up": return true;
                case "Return":
                case "KP_Enter": Run(entries[focus]); return true;
            }
            return false;
        }

        bool Move(int step)
        {
            int next = focus + step;
            while (next >= 0 && next < entries.Count && entries[next].Hidden) next += step;
            if (next < 0 || next >= entries.Count) return true; // fermo ai bordi
            focus = next;
            message = null;
            Paint();
            ShowTip();
            return true;
        }

        void Run(Entry e)
        {
            Screen top = nav.Top;
            if (e.Section == "profile")
            {
                Accounts.Switch(top, make => { message = make; if (Focused) ShowTip(); });
                return;
            }
            if (e.Section == current) { Leave(); return; }
            Leave();
            nav.Section(e.Make?.Invoke());
        }

        void Paint()
        {
            for (int i = 0; i < entries.Count; i++)
            {
                Entry e = entries[i];
                bool on = Focused && i == focus;
                if (e.Box == null) { if (on) ring.Show(); else ring.Hide(); continue; }
                e.Box.BackgroundColor = on ? Color.White : e.Section == current ? Theme.Chosen : Color.Transparent;
                shade.BackgroundColor = new Color(0f, 0f, 0f, Focused ? 0.85f : 0.45f);
                if (e.Label != null) e.Label.TextColor = on ? new Color(0.04f, 0.04f, 0.04f, 1f) : Color.White;
                else if (on) { e.Light.Hide(); e.Dark.Show(); }
                else { e.Dark.Hide(); e.Light.Show(); }
            }
        }

        // Messaggi del profilo (caricamento, errore) sotto il profilo.
        void ShowTip()
        {
            Entry e = entries[focus];
            string text = e.Box == null ? message?.Invoke() : null;
            if (string.IsNullOrEmpty(text)) { tip.Hide(); return; }
            int w = 40 + text.Length * 13;
            tipLabel.Text = text;
            tip.Size = new Size(w, 44);
            tipLabel.Size = new Size(w, 44);
            tip.Position = new Position(Theme.Margin, TopY + H + 14);
            tip.Show();
            tip.RaiseToTop();
        }
    }
}
