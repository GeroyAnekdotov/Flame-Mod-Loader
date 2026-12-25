// The window. It asks and shows; everything that is decided or changed happens in Game.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FlameModManager {

    // The list with a button in some of its rows. Whatever moves the rows makes the list paint itself, so that is when they are placed.
    class ModList : ListView {
        readonly List<KeyValuePair<ListViewItem, Button>> buttons = new List<KeyValuePair<ListViewItem, Button>>();
        public int ButtonWidth { get { return buttons.Count == 0 ? 0 : buttons.Max(b => TextRenderer.MeasureText(b.Value.Text, b.Value.Font).Width + b.Value.Image.Width * 4); } }

        public void AddButton(ListViewItem item, Button button) {
            button.Visible = false;
            buttons.Add(new KeyValuePair<ListViewItem, Button>(item, button));
            Controls.Add(button);
        }
        public void RemoveButtons() {
            foreach (var b in buttons) b.Value.Dispose();
            buttons.Clear();
        }
        protected override void WndProc(ref Message m) {
            base.WndProc(ref m);
            if (m.Msg == 0x000F && buttons.Count > 0) PlaceButtons();   // WM_PAINT
        }
        void PlaceButtons() {
            var first = TopItem;
            foreach (var b in buttons) {
                bool visible = first != null && b.Key.ListView == this && b.Key.Index >= first.Index;
                if (visible) {
                    var cell = b.Key.SubItems[b.Key.SubItems.Count - 1].Bounds;
                    visible = cell.Bottom <= ClientSize.Height;
                    cell.Inflate(-2, -2);
                    if (visible && b.Value.Bounds != cell) b.Value.Bounds = cell;
                }
                if (b.Value.Visible != visible) b.Value.Visible = visible;
            }
        }
    }

    public class MainForm : Form {
        readonly Settings settings;
        readonly string package;
        readonly List<Action> captions = new List<Action>();   // sets every text again when the language changes
        readonly ComboBox folders = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Anchor = AnchorStyles.Left | AnchorStyles.Right };
        readonly ComboBox languages = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130, Anchor = AnchorStyles.Left };
        readonly Label several = new Label { AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, Visible = false };   // only while there is a choice to make
        readonly Label status = new Label { AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right };
        readonly ModList list = new ModList { Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true, HideSelection = false, MultiSelect = false, AllowDrop = true, ShowItemToolTips = true };
        readonly Label mark = new Label { Height = 2, BackColor = SystemColors.Highlight, Visible = false, Enabled = false };   // where a dragged row would go
        readonly Label empty = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill, BackColor = SystemColors.Window, ForeColor = SystemColors.GrayText, AllowDrop = true };
        readonly TextBox details = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window };
        readonly SplitContainer split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        readonly Button browse, install, configureFlame, open, removeAll, shortcut, start, compatibility;
        readonly ToolTip hint = new ToolTip();
        readonly ContextMenuStrip menu = new ContextMenuStrip();   // what can be done with the selected mod: of its button and of the right mouse button
        Image gear, arrow;
        readonly Label languageLabel;
        Game game;
        bool filling;   // the list is being filled: a check mark is not a wish of the player
        bool busy;
        string archives;   // the folder the last mod was installed from
        string reason;  // why a shortcut could not start the game; said once the game is open here
        Call call;      // the last start of this program that named a game, and what that game was started with
        bool declined;  // the player does not want our loader in place of the one that is there; asked again at the next opening

        public MainForm(Settings settings, string package, Call call) {
            this.call = call;
            reason = call.Reason;
            this.settings = settings;
            this.package = package;
            SuspendLayout();   // until every control is there: then all sizes, given for 96 dpi, are scaled together
            Font = SystemFonts.MessageBoxFont;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(960, 620);
            StartPosition = FormStartPosition.CenterScreen;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Caption(() => base.Text = T("window.title", "version", Application.ProductVersion));

            browse = NewButton("window.browse", Browse);
            install = NewButton("tools.install", ChooseArchives);
            configureFlame = NewButton("tools.configure", ConfigureFlame);
            open = NewButton("tools.folder", () => Process.Start("explorer.exe", "\"" + game.Folder + "\""));
            removeAll = NewButton("tools.remove", RemoveEverything);
            start = NewButton(null, StartGame);
            shortcut = NewButton("tools.shortcut", CreateShortcut);
            shortcut.Anchor = AnchorStyles.None;   // beside "Start Game", in the middle of its height
            start.Font = new Font(Font.FontFamily, Font.Size * 1.2f, FontStyle.Bold);
            start.Padding = new Padding(16, 6, 16, 6);
            compatibility = new Button { FlatStyle = FlatStyle.Flat, Anchor = AnchorStyles.Left | AnchorStyles.Right, Height = 34, MaximumSize = new Size(0, 34), TextAlign = ContentAlignment.MiddleLeft, ImageAlign = ContentAlignment.MiddleLeft,
                TextImageRelation = TextImageRelation.ImageBeforeText, AutoEllipsis = true, Padding = new Padding(4, 0, 0, 0) };
            compatibility.FlatAppearance.BorderSize = 0;
            compatibility.Click += (s, e) => ShowCompatibility();

            var top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Padding = new Padding(8, 8, 8, 0) };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.Controls.Add(NewLabel("window.game"), 0, 0);
            top.Controls.Add(folders, 1, 0);
            top.Controls.Add(browse, 2, 0);
            top.Controls.Add(several, 1, 1);
            var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8, 0, 8, 0) };
            tools.Controls.AddRange(new Control[] { install, configureFlame, open });
            var second = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new Padding(8, 2, 8, 6) };
            second.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            second.Controls.Add(status, 0, 0);

            split.Panel1.Controls.Add(empty);
            split.Panel1.Controls.Add(list);
            split.Panel2.Controls.Add(details);
            list.Controls.Add(mark);
            var middle = new Panel { Dock = DockStyle.Fill, Padding = new Padding(11, 0, 11, 0) };
            middle.Controls.Add(split);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 6, Padding = new Padding(8, 4, 8, 8) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            languageLabel = NewLabel("window.language");
            removeAll.Anchor = AnchorStyles.Left;
            bottom.Controls.Add(removeAll, 0, 0);
            bottom.Controls.Add(languageLabel, 1, 0);
            bottom.Controls.Add(languages, 2, 0);
            bottom.Controls.Add(compatibility, 3, 0);
            bottom.Controls.Add(shortcut, 4, 0);
            bottom.Controls.Add(start, 5, 0);

            Controls.Add(middle);
            Controls.Add(second);
            Controls.Add(tools);
            Controls.Add(top);
            Controls.Add(bottom);
            ResumeLayout(false);
            PerformLayout();

            foreach (string column in new[] { "mods.name", "mods.order", "mods.version", "mods.kind", "mods.author", "mods.status" }) {
                var header = list.Columns.Add("");
                string key = column;
                Caption(() => header.Text = T(key));
            }
            Caption(() => empty.Text = T("mods.empty"));
            Caption(() => several.Text = T("window.several"));
            Caption(() => SendMessage(folders.Handle, 0x1703, IntPtr.Zero, T("window.select")));   // CB_SETCUEBANNER: shown while nothing is selected
            Caption(() => list.AccessibleName = T("mods.name"));
            list.Columns.Add("");   // for the buttons
            list.Columns[1].DisplayIndex = 0;   // the check mark stays beside the name: it belongs to the first column
            float scale = CurrentAutoScaleDimensions.Width / 96;
            list.SmallImageList = new ImageList { ImageSize = new Size(1, Font.Height + (int) (15 * scale)) };   // the way to give the rows a height
            gear = Glyph("\u2699", (int) (16 * scale));
            arrow = Arrow((int) (9 * scale));
            foreach (Level level in Enum.GetValues(typeof(Level))) lights[level] = Light(level, (int) (18 * scale));
            install.Image = Glyph("+", (int) (16 * scale));
            configureFlame.Image = gear;
            shortcut.Image = LinkSign((int) (16 * scale));
            Caption(() => hint.SetToolTip(shortcut, T("shortcut.hint")));
            install.TextImageRelation = configureFlame.TextImageRelation = shortcut.TextImageRelation = TextImageRelation.ImageBeforeText;
            list.ContextMenuStrip = empty.ContextMenuStrip = menu;
            menu.Opening += (s, e) => { FillMenu(); e.Cancel = menu.Items.Count == 0; };
            list.Resize += (s, e) => SizeColumns();
            list.ItemCheck += OnCheck;
            list.SelectedIndexChanged += (s, e) => ShowDetails();
            foreach (Control target in new Control[] { list, empty }) {   // archives from outside, and rows of the list
                target.DragEnter += OnDragOver;
                target.DragOver += OnDragOver;
                target.DragLeave += (s, e) => mark.Visible = false;
                target.DragDrop += OnDrop;
            }
            list.ItemDrag += (s, e) => {
                var item = (ListViewItem) e.Item;
                if (busy || e.Button != MouseButtons.Left || !(item.Tag is Mod)) return;
                item.Selected = true;
                list.DoDragDrop(item, DragDropEffects.Move);
                mark.Visible = false;
            };
            list.KeyDown += (s, e) => {   // the same without a mouse
                if (!e.Alt || (e.KeyCode != Keys.Up && e.KeyCode != Keys.Down)) return;
                e.Handled = e.SuppressKeyPress = true;
                if (Selected != null) MoveMod(Selected, game.Listed.IndexOf(Selected) + (e.KeyCode == Keys.Up ? -1 : 1));
            };
            split.SplitterMoved += (s, e) => {
                if (!split.IsHandleCreated || WindowState == FormWindowState.Minimized || !ContainsFocus) return;
                settings.Details = 100 * split.Panel2.Height / split.Height;
            };
            // Choosing a game installs the loader there, so it takes the open list: no wheel or key changes the game in passing.
            // Moving through the open list is not choosing: closed with Esc or a click elsewhere, it shows the game from before again.
            bool chosen = false;
            folders.DropDown += (s, e) => chosen = false;
            folders.SelectionChangeCommitted += (s, e) => chosen = true;
            folders.DropDownClosed += (s, e) => BeginInvoke((Action) (() => {
                var folder = (string) folders.SelectedItem;
                if (!chosen) folders.SelectedIndex = game == null ? -1 : folders.FindStringExact(game.Folder);
                else if (folder != null && (game == null || !game.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase))) OpenGame(folder);
            }));
            folders.MouseWheel += (s, e) => ((HandledMouseEventArgs) e).Handled = !folders.DroppedDown;
            folders.KeyDown += (s, e) => {
                if (folders.DroppedDown || e.Modifiers != Keys.None || e.KeyCode == Keys.Tab || e.KeyCode == Keys.F4) return;
                e.Handled = e.SuppressKeyPress = true;
                if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down || e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) folders.DroppedDown = true;
            };
            languages.SelectedIndexChanged += (s, e) => {
                if (filling) return;
                settings.Language = ((KeyValuePair<string, string>) languages.SelectedItem).Key;
                settings.Save();
                Texts.Load(settings.Language);
                foreach (var caption in captions) caption();
                ShowGame();
            };
            FormClosing += (s, e) => e.Cancel = busy;
            foreach (var caption in captions) caption();
            FormClosed += (s, e) => settings.Save();
            Load += (s, e) => {
                split.Panel1MinSize = (int) (110 * scale);
                split.Panel2MinSize = (int) (40 * scale);
                split.SplitterDistance = Math.Max(split.Panel1MinSize, Math.Min(split.Height - split.Panel2MinSize - split.SplitterWidth, split.Height * (100 - settings.Details) / 100));
            };
            Shown += (s, e) => { MinimumSize = new Size(Width * 4 / 5, Height * 4 / 5); Begin(); };
        }

        // ---- small helpers ----

        static string T(string key, params object[] args) { return Texts.Get(key, args); }
        void Caption(Action set) { captions.Add(set); }
        Label NewLabel(string key) {
            var label = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
            Caption(() => label.Text = T(key));
            return label;
        }
        Button NewButton(string key, Action click) {
            var button = new Button { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(6, 2, 6, 2), UseVisualStyleBackColor = true };
            if (key != null) Caption(() => button.Text = T(key));
            button.Click += (s, e) => click();
            return button;
        }
        Mod Selected { get { return list.SelectedItems.Count == 0 ? null : list.SelectedItems[0].Tag as Mod; } }
        void Say(string text, MessageBoxIcon icon = MessageBoxIcon.Information) { MessageBox.Show(this, text, base.Text, MessageBoxButtons.OK, icon); }
        bool Ask(string text, MessageBoxIcon icon = MessageBoxIcon.Question) { return MessageBox.Show(this, text, base.Text, MessageBoxButtons.YesNo, icon) == DialogResult.Yes; }
        static string NameOf(Mod mod) { return "\"" + mod.Name + "\"" + (mod.Info.Version == Archive.NoVersion ? "" : " " + mod.Info.Version); }
        static string Lines(IEnumerable<string> lines) { return string.Join(Environment.NewLine, lines); }
        static string Names(IEnumerable<Mod> mods) { return Lines(mods.Select(m => "  - " + m.Name)); }
        static string Messages(IEnumerable<Problem> problems) { return Lines(problems.Select(p => p.Message).Distinct()); }

        // Work with files, away from the window. False: it failed, and the player knows why.
        async Task<bool> Work(Action work) {
            busy = true;
            foreach (Control c in Controls) c.Enabled = false;
            UseWaitCursor = true;
            status.Text = T("window.busy");
            Tell(Level.Unchecked, T("compat.checking"));
            string failure = null;
            try { await Task.Run(work); }
            catch (ModError e) { failure = e.Message; }
            catch (Exception e) { failure = T("change.unexpected", "reason", e.Message); }
            UseWaitCursor = false;
            foreach (Control c in Controls) c.Enabled = true;
            busy = false;
            ShowGame();
            if (failure != null) Say(failure, MessageBoxIcon.Warning);
            return failure == null;
        }

        // ---- the game's folder ----

        void Begin() {
            filling = true;
            var found = Game.Find();
            foreach (string folder in settings.Folders.Concat(found)) AddFolder(folder);
            var names = Texts.Languages();
            languages.DisplayMember = "Value";
            foreach (var language in names) languages.Items.Add(language);
            languages.SelectedIndex = names.FindIndex(l => l.Key == Texts.Language);
            languages.Visible = languageLabel.Visible = names.Count > 1;
            filling = false;
            ShowGame();
            if (settings.Open != "" && Game.IsGame(settings.Open)) Choose(settings.Open);
            // Nothing is installed into a game the player has not chosen. A single one is offered, but not after "Remove everything";
            // of several the player takes one from the list.
            else if ((settings.Folders.Count == 0 || settings.Open != "") && found.Count == 1 && folders.Items.Count == 1 && Ask(T("window.found", "folder", found[0]))) Choose(found[0]);
            else SayReason();
        }
        /// <summary>The program was started once more: this window comes to the front, with the game that was named. A shortcut for the game that
        /// is open here starts it from here. False: it is for another game, which is not this window's affair.</summary>
        public bool Called(Call later) {
            if (later.Start) {
                if (game == null || !game.Folder.Equals(later.Folder, StringComparison.OrdinalIgnoreCase)) return false;
                if (!busy && IsWindowEnabled(Handle)) {
                    if (game.Plan().Step == LoaderStep.Repair) ToFront();   // there will be a question
                    call = later;
                    BeginInvoke((Action) StartGame);                        // the other program is answered first
                    return true;
                }
            }
            ToFront();
            reason = later.Reason;
            if (busy || !IsWindowEnabled(Handle)) return true;
            if (later.Folder != "" && Game.IsGame(later.Folder)) {
                call = later;
                if (game == null || !game.Folder.Equals(later.Folder, StringComparison.OrdinalIgnoreCase)) { BeginInvoke((Action) (() => Choose(later.Folder))); return true; }
            }
            BeginInvoke((Action) SayReason);
            return true;
        }
        void SayReason() {
            string text = reason;
            reason = "";
            if (text != "") Say(text, MessageBoxIcon.Warning);
        }
        void ToFront() {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            SetForegroundWindow(GetLastActivePopup(Handle));   // an open question goes first, and is not taken away
        }
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr window);

        void Choose(string folder) {
            AddFolder(folder);
            folders.SelectedItem = folders.Items.Cast<string>().First(f => f.Equals(folder, StringComparison.OrdinalIgnoreCase));
            OpenGame((string) folders.SelectedItem);
        }
        void AddFolder(string folder) {
            if (Game.IsGame(folder) && !folders.Items.Cast<string>().Contains(folder, StringComparer.OrdinalIgnoreCase)) folders.Items.Add(folder);
        }

        void Browse() {
            using (var dialog = new FolderBrowserDialog { Description = T("window.choose_game"), ShowNewFolderButton = false }) {
                if (game != null) dialog.SelectedPath = game.Folder;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string folder = dialog.SelectedPath.TrimEnd('\\');
                if (!Game.IsGame(folder)) { Say(T("game.not_a_game", "folder", folder, "file", Game.Executable), MessageBoxIcon.Warning); return; }
                if (game == null || !game.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase)) Choose(folder);
            }
        }

        async void OpenGame(string folder) {
            game = null;
            declined = false;
            try {
                game = new Game(folder, package);
                settings.Remember(game.Folder);
            } catch (Exception e) {
                if (!(e is ModError || e is IOException || e is UnauthorizedAccessException)) throw;
                Say(e.Message, MessageBoxIcon.Warning);
            }
            ShowGame();
            if (game != null) await Arrange();
            SayReason();
        }

        void ShowGame() {
            string selected = Selected == null ? null : Selected.Id;
            filling = true;
            list.BeginUpdate();
            list.RemoveButtons();
            list.Items.Clear();
            var state = game == null ? LoaderStatus.Missing : game.Status;
            found = game == null ? new Compatibility() : game.Compatibility();
            if (game != null) {
                var build = game.Loader;
                int place = 0;
                foreach (var mod in game.Listed) {
                    bool usable = !found.Unusable.Contains(mod) && game.CheckAlone(mod, build).Count == 0;
                    var kinds = new List<string>();
                    if (mod.Modules.Count > 0) kinds.Add(T("mods.module"));
                    if (mod.Resources.Count > 0) kinds.Add(T("mods.resources"));
                    if (mod.GameFiles.Count > 0) kinds.Add(T("mods.files"));
                    string text = !usable ? T("mods.unusable") : !mod.Enabled ? T("mods.disabled") : state == LoaderStatus.Missing ? T("mods.waiting")
                        : found.Problems.Any(p => p.Mods.Contains(mod)) ? T("mods.problem") : T("mods.enabled");
                    var item = new ListViewItem(new[] { mod.Name, Grip + (mod.Enabled ? (++place).ToString() : ""), mod.Info.Version, string.Join(", ", kinds), mod.Info.Author, text, "" }) { Tag = mod, Checked = mod.Enabled };
                    if (!mod.Enabled) item.ForeColor = SystemColors.GrayText;
                    list.Items.Add(item);
                    if (mod.Id == selected) item.Selected = true;
                    AddActions(item);
                }
                foreach (var module in game.ForeignModules()) AddByHand(module.Name, module.Version ?? "", T("mods.module"), module);
                foreach (string pack in game.ForeignPacks()) AddByHand(pack, "", T("mods.resources"), pack);
                switch (state) {
                    case LoaderStatus.Missing: status.Text = !game.OtherFlame ? T("loader.missing") : game.LoaderVersion == "" ? T("loader.missing_other_flame") : T("loader.missing_other_version", "version", game.LoaderVersion, "new_version", game.PackageVersion); break;
                    case LoaderStatus.OtherVersion:
                        bool newer = Manifest.CompareVersions(game.LoaderVersion, game.PackageVersion) > 0;
                        status.Text = T(newer ? "loader.newer_version" : "loader.older_version", "version", game.LoaderVersion, "new_version", game.PackageVersion);
                        break;
                    case LoaderStatus.Damaged: status.Text = T("loader.damaged"); break;
                    default: status.Text = T("loader.installed", "version", game.LoaderVersion); break;
                }
                if (!game.TestedEdition) status.Text += " " + T("loader.untested");
            } else status.Text = T("window.no_game");
            several.Visible = game == null && folders.Items.Count > 1;
            list.EndUpdate();
            filling = false;
            SizeColumns();
            empty.Visible = game != null && list.Items.Count == 0;
            removeAll.Enabled = game != null && game.HasTraces;
            install.Enabled = open.Enabled = shortcut.Enabled = start.Enabled = game != null;
            configureFlame.Enabled = game != null && state != LoaderStatus.Missing;
            start.Text = T(game != null && state == LoaderStatus.Missing && game.OtherFlame ? "mods.start_plain" : "mods.start");
            ShowDetails();
            if (game == null) Tell(Level.Unchecked, T("compat.no_game"));
            else if (found.Level == Level.Blocked) Tell(Level.Blocked, T("compat.blocked", "count", found.Errors.Count));
            else if (found.Unusable.Count > 0 && found.Unusable.Count == found.Warnings.Count) Tell(Level.Warning, T("compat.some_unusable", "count", found.Unusable.Count));
            else if (found.Level == Level.Warning) Tell(Level.Warning, T("compat.warnings", "count", found.Warnings.Count));
            else Tell(Level.Fine, T(game.Mods.Any(m => m.Enabled) ? "compat.fine" : "compat.nothing"));
        }

        // The line beside "Start Game". Its colour is never alone: the sign in it and the text say the same.
        void Tell(Level level, string text) {
            compatibility.Image = lights[level];
            compatibility.Text = " " + text;
            compatibility.AccessibleName = text;
            compatibility.Enabled = game != null && !busy;
            hint.SetToolTip(compatibility, T("compat.details"));
        }
        void ShowCompatibility() {
            var text = new List<string> { compatibility.Text.Trim(), status.Text };
            Action<string, List<string>> part = (title, lines) => {
                if (lines.Count == 0) return;
                text.Add("");
                text.Add(T(title));
                text.AddRange(lines.Select(l => "  - " + l));
            };
            part("details.problems", found.Errors);
            part("details.warnings", found.Warnings);
            part("details.notes", found.Notes);
            ShowText(T("compat.title"), text);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr number, string text);
        [DllImport("user32.dll")] static extern bool ShowScrollBar(IntPtr window, int bar, bool show);
        void SizeColumns() {
            if (list.Columns.Count < 7) return;
            int last = list.ButtonWidth, order = TextRenderer.MeasureText(list.Columns[1].Text + Grip, Font).Width;
            int width = list.ClientSize.Width - 4 - last - order;
            if (last < list.Columns[6].Width) list.Columns[6].Width = last;   // never wider than the list in between: that would leave a scroll bar
            list.Columns[1].Width = order;
            list.Columns[2].Width = width * 11 / 100;
            list.Columns[3].Width = width * 20 / 100;
            list.Columns[4].Width = width * 17 / 100;
            list.Columns[5].Width = width * 20 / 100;
            list.Columns[0].Width = width - list.Columns[2].Width - list.Columns[3].Width - list.Columns[4].Width - list.Columns[5].Width;
            if (last > list.Columns[6].Width) list.Columns[6].Width = last;
            ShowScrollBar(list.Handle, 0, false);   // the columns fit; a smaller window has shown it before they did
        }

        const string Grip = "\u22EE\u22EE  ";
        Compatibility found = new Compatibility();   // when the list was filled
        readonly Dictionary<Level, Image> lights = new Dictionary<Level, Image>();

        // Below the list: what the mod is, and what keeps this one from running. How all of them stand together is beside "Start Game".
        void ShowDetails() {
            if (game == null) { details.Text = ""; return; }
            var mod = Selected;
            var text = new List<string>();
            if (mod != null) {
                text.Add(NameOf(mod));
                if (mod.Info.Description != "") text.Add(Description(mod));
                foreach (var other in game.ConfiguratorsFor(mod).Where(c => game.TargetOf(c) == null)) text.Add(T("details.configurator_unfit", "mod", NameOf(other)));
                var against = found.Problems.Where(p => p.Mods.Contains(mod)).ToList();
                if (mod.Enabled) { if (against.Count > 0) { text.Add(""); text.Add(Messages(against)); } }
                else {
                    var choice = game.Enabling(mod);
                    against = choice.Blocked.Concat(choice.Reasons).ToList();
                    if (against.Count > 0) { text.Add(""); text.Add(T(choice.Blocked.Count > 0 ? "details.blocked" : "details.instead")); text.Add(Messages(against)); }
                }
            } else if (list.SelectedItems.Count > 0) {
                text.Add(list.SelectedItems[0].Text);
                text.Add(ByHand(list.SelectedItems[0].Tag));
            } else {
                text.Add(T("details.none"));
                if (game.Waiting.Count > 0) text.Add(T("details.waiting", "mods", string.Join(", ", game.Waiting.Select(NameOf))));
            }
            details.Text = Lines(text);
        }
        static string Description(Mod mod) { return mod.Info.Description.Replace("\r", "").Replace("\n", Environment.NewLine); }
        static string ByHand(object tag) { return tag is ModuleFile ? T("details.by_hand") : T("details.by_hand_pack"); }

        void ShowInformation() {
            var item = list.SelectedItems[0];
            var mod = item.Tag as Mod;
            var text = new List<string> { mod == null ? item.Text + " " + item.SubItems[2].Text : NameOf(mod), "" };
            if (mod == null) text.Add(ByHand(item.Tag));
            else {
                if (mod.Info.Description != "") { text.Add(Description(mod)); text.Add(""); }
                if (mod.Info.Author != "") text.Add(T("details.author", "author", mod.Info.Author));
                if (mod.Info.Website != "") text.Add(T("details.website", "website", mod.Info.Website));
                if (mod.Info.License != "") text.Add(T("details.license", "license", mod.Info.License));
                text.Add(T("details.id", "id", mod.Id));
                if (mod.Info.Loader != "") text.Add(T("details.loader", "version", mod.Info.Loader));
                if (mod.Info.Requires.Count > 0) text.Add(T("details.needs", "mods", string.Join(", ", mod.Info.Requires.Select(r => r.Id + (r.Version == null ? "" : " " + r.Version)))));
                if (mod.Info.Conflicts.Count > 0) text.Add(T("details.excludes", "mods", string.Join(", ", mod.Info.Conflicts)));
                text.Add("");
                if (mod.Modules.Count > 0) text.Add(T("details.replaces", "count", mod.Modules.Sum(m => m.Replaces.Count)));
                if (mod.Resources.Count > 0) text.Add(T("details.resource_files", "count", mod.Resources.Count));
                if (mod.GameFiles.Count > 0) text.Add(T("details.game_files", "count", mod.GameFiles.Count));
                var by = game.ConfiguratorOf(mod);
                if (by != null && by != mod) text.Add(T("details.configured_by", "mod", NameOf(by)));
                if (by != null) text.Add(T("details.settings", "folder", game.SettingsOf(mod).Substring(game.Folder.Length + 1)));
                text.Add(T("details.folder", "folder", mod.Folder));
            }
            ShowText(T("mods.information").Replace("&", ""), text);
        }
        void ShowText(string title, List<string> text) {
            float scale = CurrentAutoScaleDimensions.Width / 96;
            using (var window = new Form { Text = title, Font = Font, Icon = Icon, StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false,
                MinimizeBox = false, MaximizeBox = false, ClientSize = new Size((int) (560 * scale), (int) (340 * scale)), Padding = new Padding((int) (11 * scale)) }) {
                var box = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window, Text = Lines(text) };
                var close = new Button { Text = T("details.close"), DialogResult = DialogResult.Cancel, AutoSize = true, Anchor = AnchorStyles.Right };
                var foot = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 1, Padding = new Padding(0, (int) (8 * scale), 0, 0) };
                foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                foot.Controls.Add(close, 0, 0);
                window.Controls.Add(box);
                window.Controls.Add(foot);
                window.AcceptButton = window.CancelButton = close;
                window.Shown += (s, e) => { box.Select(0, 0); close.Select(); };
                window.ShowDialog(this);
            }
        }

        // ---- the loader ----

        // Brings the loader in order, without a word where nothing can be lost. False: that failed, or everything was removed.
        async Task<bool> Arrange() {
            bool done = await PutInOrder();
            if (game != null) game.TellWhereWeAre(Application.ExecutablePath);
            return done;
        }
        async Task<bool> PutInOrder() {
            game.FollowFlame();
            for (int step = 0; step < 3; ++step) {   // a repair may be followed by an update
                var plan = game.Plan();
                switch (plan.Step) {
                    case LoaderStep.None: case LoaderStep.Newer: return true;
                    case LoaderStep.FinishRemoval: await RemoveNow(); return false;
                    case LoaderStep.Repair:
                        if (!Ask(T("loader.repair_question", "files", Lines(plan.Changed)), MessageBoxIcon.Warning)) return true;
                        break;
                    case LoaderStep.ReplaceFlame: case LoaderStep.Update:
                        if (!declined) declined = !Ask(Offer(plan));
                        if (declined) return true;
                        break;
                }
                List<Mod> unfit = null;
                if (!await Work(() => unfit = game.CarryOut(plan))) return false;
                if (plan.Unfit.Count == 0 && unfit.Count > 0) Say(T("loader.disabled_by_update", "mods", Names(unfit)));
            }
            return true;
        }
        string Offer(LoaderPlan plan) {
            var text = new List<string> { plan.Step == LoaderStep.Update ? T("loader.update_question", "version", plan.From, "new_version", game.PackageVersion)
                : T("loader.replace_question", "new_version", game.PackageVersion) };
            if (plan.Unfit.Count > 0) text.Add(T("loader.update_unfit", "mods", Names(plan.Unfit)));
            if (plan.UnfitByHand.Count > 0) text.Add(T("loader.update_unfit_by_hand", "files", Lines(plan.UnfitByHand.Select(f => "  - " + f))));
            if (text.Count == 1 && game.Mods.Any(m => m.Enabled)) text.Add(T("loader.update_fits"));
            return string.Join(Environment.NewLine + Environment.NewLine, text);
        }

        async void RemoveEverything() {
            if (Ask(T("loader.remove_question", "count", game.Listed.Count), MessageBoxIcon.Warning)) await RemoveNow();
        }
        async Task RemoveNow() {
            List<string> unknown = null;
            if (!await Work(() => unknown = game.RemoveEverything())) return;
            // The game is left: choosing it installs the loader, and that is for the player to do again.
            game = null;
            folders.SelectedIndex = -1;
            settings.Open = "";
            settings.Save();
            ShowGame();
            if (unknown.Count > 0) Say(T("loader.unknown", "files", Lines(unknown)), MessageBoxIcon.Warning);
            else Say(T("loader.removed"));
        }

        async void StartGame() {
            if (!await Arrange()) return;   // what could not be done when the game was opened
            Launch(() => game.Start(call.Folder.Equals(game.Folder, StringComparison.OrdinalIgnoreCase) ? call.Options : ""));
        }
        void CreateShortcut() {
            try {
                string file = Shortcut.Create(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Application.ExecutablePath, game.Folder);
                Say(T("shortcut.made", "name", Path.GetFileNameWithoutExtension(file)));
            } catch (Exception e) {
                if (!(e is IOException || e is UnauthorizedAccessException || e is COMException)) throw;
                Say(T("shortcut.failed", "reason", e.Message), MessageBoxIcon.Warning);
            }
        }
        async void ConfigureFlame() {
            if (await Arrange()) Launch(game.ConfigureFlame);
        }
        // Flame's settings are open in both cases, and there the player can change the order of the resource packs.
        void Launch(Func<Process> run) {
            try {
                var process = run();
                if (process == null) return;
                process.SynchronizingObject = this;
                process.Exited += (s, e) => { process.Dispose(); AfterFlame(); };
                process.EnableRaisingEvents = true;
            } catch (ModError e) { ToFront(); Say(e.Message, MessageBoxIcon.Warning); }
            catch (Win32Exception e) { Say(T("start.failed", "reason", e.Message), MessageBoxIcon.Warning); }
        }
        async void AfterFlame() {
            if (busy || game == null || !CanFocus) return;   // a question is open; the next start looks again
            game.FollowFlame();
            ShowGame();
            if (game.Plan().Step == LoaderStep.Automatic) await Arrange();
        }

        // ---- mods ----

        // a document may open in a program that runs already: then there is no process
        void Configure(Mod mod) { Open(() => game.Configure(mod)); }
        void Open(Func<Process> open) {
            try { using (open()) { } }
            catch (Exception e) {
                if (!(e is ModError || e is IOException || e is Win32Exception)) throw;
                Say(e.Message, MessageBoxIcon.Warning);
            }
        }

        static Image Glyph(string glyph, int size) {
            var image = new Bitmap(size, size);
            using (var g = Graphics.FromImage(image))
            using (var font = new Font("Segoe UI Symbol", size * 0.95f, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(SystemColors.ControlText))
            using (var middle = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.DrawString(glyph, font, brush, new RectangleF(0, 0, size, size), middle);
            }
            return image;
        }
        static Image Light(Level level, int size) {
            var image = new Bitmap(size, size);
            var color = level == Level.Fine ? Color.FromArgb(16, 137, 62) : level == Level.Warning ? Color.FromArgb(247, 180, 0) : level == Level.Blocked ? Color.FromArgb(209, 52, 56) : Color.FromArgb(138, 136, 134);
            using (var g = Graphics.FromImage(image)) using (var brush = new SolidBrush(color)) using (var pen = new Pen(level == Level.Warning ? Color.Black : Color.White, size / 9f)) {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(brush, 0, 0, size - 1, size - 1);
                Func<double, double, PointF> at = (x, y) => new PointF((float) x * (size - 1), (float) y * (size - 1));
                switch (level) {
                    case Level.Fine: g.DrawLines(pen, new[] { at(0.27, 0.52), at(0.44, 0.69), at(0.74, 0.33) }); break;
                    case Level.Warning: g.DrawLine(pen, at(0.5, 0.2), at(0.5, 0.58)); g.DrawLine(pen, at(0.5, 0.68), at(0.5, 0.8)); break;
                    case Level.Blocked: g.DrawLine(pen, at(0.32, 0.32), at(0.68, 0.68)); g.DrawLine(pen, at(0.32, 0.68), at(0.68, 0.32)); break;
                    default: g.DrawLine(pen, at(0.28, 0.5), at(0.72, 0.5)); break;
                }
            }
            return image;
        }
        // a sheet with the arrow Windows puts on a shortcut
        static Image LinkSign(int size) {
            var image = new Bitmap(size, size);
            Func<double, double, PointF> at = (x, y) => new PointF((float) x * (size - 1), (float) y * (size - 1));
            using (var g = Graphics.FromImage(image)) using (var pen = new Pen(SystemColors.ControlText, size / 12f)) using (var brush = new SolidBrush(SystemColors.ControlText)) {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.DrawLines(pen, new[] { at(0.45, 0.12), at(0.1, 0.12), at(0.1, 0.9), at(0.88, 0.9), at(0.88, 0.55) });
                g.DrawLine(pen, at(0.38, 0.62), at(0.8, 0.2));
                g.FillPolygon(brush, new[] { at(0.58, 0.04), at(0.98, 0.04), at(0.98, 0.44) });
            }
            return image;
        }
        static Image Arrow(int size) {
            var image = new Bitmap(size, size);
            using (var g = Graphics.FromImage(image)) using (var brush = new SolidBrush(SystemColors.ControlText)) {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillPolygon(brush, new[] { new PointF(0, size * 0.3f), new PointF(size, size * 0.3f), new PointF(size / 2f, size * 0.85f) });
            }
            return image;
        }

        void AddActions(ListViewItem item) {
            var button = new Button { Text = T("mods.actions"), Image = arrow, TextImageRelation = TextImageRelation.TextBeforeImage, UseVisualStyleBackColor = true, Font = Font };
            button.AccessibleName = button.Text + " " + item.Text;
            button.Click += (s, e) => { item.Selected = true; menu.Show(button, new Point(0, button.Height)); };
            list.AddButton(item, button);
        }
        // what the loader or Flame takes, but this program has not installed
        void AddByHand(string name, string version, string kind, object tag) {
            var item = new ListViewItem(new[] { name, "", version, kind, "", T("mods.by_hand"), "" }) { Tag = tag, Checked = true };
            list.Items.Add(item);
            AddActions(item);
        }

        // Only what can be done with the selected mod. Without one: the configurators nobody sees otherwise.
        void FillMenu() {
            menu.Items.Clear();
            if (busy || game == null) return;
            if (list.SelectedItems.Count == 0) {
                foreach (var one in game.Waiting) AddRemoval(one, true);
                return;
            }
            var mod = Selected;
            if (mod != null) {
                if (game.ConfiguratorOf(mod) != null) menu.Items.Add(T("mods.configure"), gear, (s, e) => Configure(mod));
                if (mod.Readme != null) menu.Items.Add(T("mods.readme"), null, (s, e) => Open(() => Game.ShowReadme(mod)));
                string link = mod.Info.Link;
                if (link != null) menu.Items.Add(T("mods.website"), null, (s, e) => Open(() => Process.Start(link))).ToolTipText = link;
            }
            menu.Items.Add(T("mods.information"), null, (s, e) => ShowInformation());
            if (mod == null) return;
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(T(mod.Enabled ? "mods.disable" : "mods.enable"), null, async (s, e) => await Toggle(mod));
            menu.Items.Add(new ToolStripSeparator());
            var separate = game.ConfiguratorsFor(mod);
            foreach (var one in separate) AddRemoval(one, separate.Count > 1);
            menu.Items.Add(T("mods.remove"), null, (s, e) => RemoveMod(mod));
        }
        void AddRemoval(Mod configurator, bool named) {
            string text = T("mods.remove_configurator") + (named ? ": " + NameOf(configurator).Replace("&", "&&") : "");
            menu.Items.Add(text, null, (s, e) => RemoveConfigurator(configurator));
        }

        async void RemoveConfigurator(Mod configurator) {
            if (Ask(T("remove.configurator_question", "mod", NameOf(configurator)))) await Work(() => game.Remove(configurator));
        }

        void ChooseArchives() {
            using (var dialog = new OpenFileDialog { Title = T("mods.choose_archive"), Filter = T("mods.archives") + " (*.zip)|*.zip", Multiselect = true }) {
                string examples = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "mods");
                dialog.InitialDirectory = archives ?? (Directory.Exists(examples) ? examples : "");
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                archives = Path.GetDirectoryName(dialog.FileNames[0]);
                InstallArchives(dialog.FileNames);
            }
        }

        async void InstallArchives(string[] archives) {
            var configurators = new List<Mod>();
            foreach (string archive in archives) {
                Mod opened = null;
                if (!await Work(() => opened = game.Open(archive))) continue;
                var before = game.Mods.FirstOrDefault(m => m.Id == opened.Id);
                string question = before != null ? T("install.replace_question", "old", NameOf(before), "new", NameOf(opened))
                    : T("install.question", "mod", NameOf(opened));
                if (opened.Info.Author != "") question += Environment.NewLine + T("install.by", "author", opened.Info.Author);
                bool code = opened.Modules.Count > 0 || opened.Info.IsProgram;
                if (code) question += Environment.NewLine + Environment.NewLine + T("install.warning");
                if (!Ask(question, code ? MessageBoxIcon.Warning : MessageBoxIcon.Question)) { await Work(() => game.Forget(opened)); continue; }
                bool wasEnabled = before != null && before.Enabled;
                Mod mod = null;
                if (!await Work(() => mod = game.Install(opened))) continue;
                var shown = game.TargetOf(mod) ?? mod;
                foreach (ListViewItem item in list.Items) item.Selected = item.Tag == shown;
                if (mod.Info.For != null) { configurators.Add(mod); continue; }   // there is nothing to enable
                if (wasEnabled) {
                    if (!mod.Enabled) Say(T("install.now_disabled", "mod", mod.Name), MessageBoxIcon.Warning);
                } else if (before == null) {
                    if (Ask(T("install.enable_question", "mod", mod.Name))) await Enable(mod);
                }
            }
            // its mod may have come after it in the same choice
            foreach (var one in configurators.Where(c => game != null && game.Mods.Contains(c) && game.TargetOf(c) == null))
                Say(T("install.configurator_waits", "mod", one.Name, "needed", one.Info.For.Id + (one.Info.For.Version == null ? "" : " " + one.Info.For.Version)));
        }

        async void OnCheck(object sender, ItemCheckEventArgs e) {
            if (filling) return;
            var mod = list.Items[e.Index].Tag as Mod;
            e.NewValue = e.CurrentValue;   // the mark follows what has really happened
            if (busy || mod == null) return;
            await Task.Yield();            // the list finishes this event first
            await Toggle(mod);
        }

        async Task Toggle(Mod mod) {
            if (!mod.Enabled) { await Enable(mod); return; }
            var gone = game.With(mod);
            if (gone.Count > 1 && !Ask(T("enable.dependents", "mod", mod.Name, "mods", Names(gone.Skip(1))))) return;
            await Work(() => game.SetEnabled(game.Mods.Where(m => m.Enabled && !gone.Contains(m)).ToList()));
        }

        async Task Enable(Mod mod) {
            var choice = game.Enabling(mod);
            if (choice.Blocked.Count > 0) { Say(T("enable.blocked", "mod", mod.Name, "problems", Messages(choice.Blocked)), MessageBoxIcon.Warning); return; }
            if (choice.Also.Count > 0 && !Ask(T("enable.also", "mod", mod.Name, "mods", Names(choice.Also)))) return;
            if (choice.Instead.Count > 0 && !Ask(T("enable.instead", "mod", mod.Name, "problems", Messages(choice.Reasons), "mods", Names(choice.Instead)), MessageBoxIcon.Warning)) return;
            await Work(() => game.SetEnabled(choice.Result));
        }

        async void RemoveMod(Mod mod) {
            var gone = game.With(mod);
            var along = game.ConfiguratorsFor(mod);
            string question = gone.Count > 1 ? T("remove.dependents", "mod", mod.Name, "mods", Names(gone.Skip(1))) : T("remove.question", "mod", mod.Name);
            if (along.Count > 0) question += Environment.NewLine + Environment.NewLine + T("remove.with_configurator", "mods", string.Join(", ", along.Select(NameOf)));
            if (Ask(question)) await Work(() => game.Remove(mod));
        }

        // ---- the order ----

        async void MoveMod(Mod mod, int to) {
            var above = new List<Mod>();
            if (await Work(() => above = game.Move(mod, to)) && above.Count > 0) Say(T("mods.stays_above", "mod", mod.Name, "mods", Names(above)));
            list.Focus();
            if (list.SelectedItems.Count > 0) { list.SelectedItems[0].Focused = true; list.SelectedItems[0].EnsureVisible(); }
        }

        // The place in front of which a dragged row would go. What was added by hand is behind all the others and stays there.
        int PlaceAt(Point screen) {
            var point = list.PointToClient(screen);
            int count = game.Listed.Count;
            var item = list.GetItemAt(list.ClientSize.Width / 2, point.Y);
            if (item == null) return list.TopItem != null && point.Y < list.TopItem.Bounds.Top ? list.TopItem.Index : count;
            return Math.Min(count, item.Index + (point.Y > item.Bounds.Top + item.Bounds.Height / 2 ? 1 : 0));
        }

        void OnDragOver(object sender, DragEventArgs e) {
            e.Effect = DragDropEffects.None;
            mark.Visible = false;
            if (busy || game == null) return;
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effect = DragDropEffects.Copy; return; }
            if (!e.Data.GetDataPresent(typeof(ListViewItem)) || list.Items.Count == 0) return;
            e.Effect = DragDropEffects.Move;
            int place = PlaceAt(new Point(e.X, e.Y));
            foreach (int near in new[] { place - 1, place }) if (near >= 0 && near < list.Items.Count) list.EnsureVisible(near);   // scrolls at the edges
            int y = place < list.Items.Count ? list.Items[place].Bounds.Top : list.Items[place - 1].Bounds.Bottom;
            mark.SetBounds(0, y - 1, list.ClientSize.Width, 2);
            mark.Visible = true;
            mark.BringToFront();
        }

        void OnDrop(object sender, DragEventArgs e) {
            mark.Visible = false;
            if (busy || game == null) return;
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null) { BeginInvoke((Action) (() => InstallArchives(files))); return; }
            var item = e.Data.GetData(typeof(ListViewItem)) as ListViewItem;
            var mod = item == null || item.ListView != list ? null : item.Tag as Mod;
            if (mod == null) return;
            int from = game.Listed.IndexOf(mod), to = PlaceAt(new Point(e.X, e.Y));
            if (to > from) --to;   // its own row leaves
            if (to != from) BeginInvoke((Action) (() => MoveMod(mod, to)));
        }
    }
}
