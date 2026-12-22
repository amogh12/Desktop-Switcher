using System.Drawing.Drawing2D;

namespace DesktopSwitcher;

class WinView
{
    public IntPtr Handle;
    public string Title = "";
    public Bitmap? Icon;
}

class DeskView
{
    public string Mon = "";
    public int Index;
    public string Label = "";
    public bool Current;
    public List<WinView> Windows = new();
}

class MonView
{
    public string Title = "";
    public bool HasMouse;
    public List<DeskView> Desks = new();
}

// Shows every desktop on every monitor with its windows. Type to search, click or press Enter to go there.
class Overview : Form
{
    sealed class Canvas : Control
    {
        public Canvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
        }
    }

    sealed class Card
    {
        public DeskView Desk = new();
        public Rectangle Box;
        public int Capacity;   // how many window rows fit
    }

    enum HitKind { Desktop, Window, Rename }
    record Hit(Rectangle Area, Card Card, WinView? Win, HitKind Kind);
    record Target(Card Card, WinView? Win);

    static Color Back => Theme.Page;
    static Color CardBack => Theme.Card;
    static Color CardHot => Theme.Hover;
    static Color Accent => Theme.Accent;
    static Color Edge => Theme.Line;
    static Color Muted => Theme.Muted;
    const TextFormatFlags TextStyle = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
                                    | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;

    readonly Switcher app;
    readonly List<MonView> data;
    readonly List<Card> cards = new();
    readonly List<(Rectangle area, string text)> headings = new();
    readonly List<Hit> hits = new();
    List<Target> targets = new();
    int selected = -1;
    bool closing;
    Point lastMouse;
    Card? renaming;

    readonly TextBox search = new() { BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Input, ForeColor = Theme.Text };
    readonly TextBox rename = new() { Visible = false, MaxLength = Settings.MaxNameLength, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Input, ForeColor = Theme.Text };
    readonly Panel scroll = new() { AutoScroll = true };
    readonly Canvas canvas = new();
    readonly Label help = new();
    readonly Font bold = new("Segoe UI", 10F, FontStyle.Bold);
    readonly Font symbol = new("Segoe UI Symbol", 9F);
    readonly float scale;

    int S(int px) => (int)Math.Round(px * scale);

    public Overview(Switcher app, List<MonView> data)
    {
        this.app = app; this.data = data;
        AutoScaleMode = AutoScaleMode.None;   // sizes below are scaled by S()
        scale = DeviceDpi / 96f;
        Text = "Desktop overview";
        Font = new Font("Segoe UI", 9F);
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; KeyPreview = true;
        StartPosition = FormStartPosition.Manual; BackColor = Back; ForeColor = Theme.Text;

        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        int pad = S(20), gap = S(12), cardW = S(250);
        int most = Math.Max(1, data.Count == 0 ? 1 : data.Max(m => m.Desks.Count));
        int room = (int)(area.Width * 0.92) - 2 * pad;
        int cols = Math.Clamp((room + gap) / (cardW + gap), 1, most);
        int contentW = cols * cardW + (cols - 1) * gap;
        int contentH = LayoutCards(cols, cardW, gap);

        search.Font = new Font("Segoe UI", 12F);
        search.PlaceholderText = "Type to find a window";
        search.AccessibleName = "Find a window";
        search.SetBounds(pad, pad, contentW, search.PreferredHeight);

        int top = pad + search.PreferredHeight + S(14), bottom = S(40);
        int viewH = Math.Min(contentH, (int)(area.Height * 0.92) - top - bottom);
        int bar = contentH > viewH ? SystemInformation.VerticalScrollBarWidth : 0;

        canvas.BackColor = Back;
        canvas.SetBounds(0, 0, contentW, contentH);
        canvas.Paint += (_, e) => PaintCards(e.Graphics);
        canvas.MouseMove += (_, e) => OnCanvasMove(e.Location);
        canvas.MouseClick += (_, e) => OnCanvasClick(e);
        canvas.Controls.Add(rename);
        scroll.SetBounds(pad, top, contentW + bar, viewH);
        scroll.Controls.Add(canvas);
        scroll.HandleCreated += (_, _) => Theme.ApplyScrollBars(scroll.Handle);

        help.Text = "Enter: go there    Arrows: choose    F2: rename desktop    Esc: close";
        help.ForeColor = Muted; help.TextAlign = ContentAlignment.MiddleLeft;
        help.SetBounds(pad, top + viewH, contentW, bottom);

        Controls.Add(search); Controls.Add(scroll); Controls.Add(help);
        ClientSize = new Size(contentW + bar + 2 * pad, top + viewH + bottom);
        Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);

        search.TextChanged += (_, _) => BuildTargets();
        rename.LostFocus += (_, _) => EndRename(true);
        lastMouse = Cursor.Position;
        BuildTargets();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);   // rounded corners on Windows 11
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Native.SetForegroundWindow(Handle);
        search.Focus();
        ScrollToSelected();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (closing || !IsHandleCreated) return;
        closing = true;
        BeginInvoke(new Action(Close));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        closing = true;
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var w in data.SelectMany(m => m.Desks).SelectMany(d => d.Windows)) { w.Icon?.Dispose(); w.Icon = null; }
            bold.Dispose(); symbol.Dispose();
        }
        base.Dispose(disposing);
    }

    // ---------- layout ----------

    int HeaderH => S(36);
    int RowH => S(26);

    int LayoutCards(int cols, int cardW, int gap)
    {
        int y = 0;
        for (int m = 0; m < data.Count; m++)
        {
            var mon = data[m];
            if (m > 0) y += S(10);
            headings.Add((new Rectangle(0, y, cols * (cardW + gap) - gap, S(28)), mon.Title));
            y += S(32);
            for (int i = 0; i < mon.Desks.Count; i += cols)
            {
                var row = mon.Desks.Skip(i).Take(cols).ToList();
                int capacity = Math.Clamp(row.Max(d => d.Windows.Count), 3, 8);
                int h = HeaderH + capacity * RowH + S(8);
                for (int c = 0; c < row.Count; c++)
                    cards.Add(new Card { Desk = row[c], Box = new Rectangle(c * (cardW + gap), y, cardW, h), Capacity = capacity });
                y += h + gap;
            }
        }
        return Math.Max(y, S(80));
    }

    // ---------- search and selection ----------

    string Query => search.Text.Trim();
    bool Matches(WinView w) => Query.Length == 0 || w.Title.Contains(Query, StringComparison.CurrentCultureIgnoreCase);

    void BuildTargets()
    {
        targets = new();
        foreach (var c in cards)
        {
            if (Query.Length == 0 || c.Desk.Label.Contains(Query, StringComparison.CurrentCultureIgnoreCase)) targets.Add(new Target(c, null));
            foreach (var w in c.Desk.Windows.Where(Matches)) targets.Add(new Target(c, w));
        }
        if (Query.Length == 0)
        {
            var mouse = data.FirstOrDefault(m => m.HasMouse) ?? data.FirstOrDefault();
            var desk = mouse?.Desks.FirstOrDefault(d => d.Current);
            selected = targets.FindIndex(t => t.Win == null && t.Card.Desk == desk);
        }
        else
        {
            selected = targets.FindIndex(t => t.Win != null);   // prefer a window over a desktop name
        }
        if (selected < 0 && targets.Count > 0) selected = 0;
        ScrollToSelected();
        canvas.Invalidate();
    }

    Target? Selected => selected >= 0 && selected < targets.Count ? targets[selected] : null;

    void Step(int dir)
    {
        if (targets.Count == 0) return;
        selected = (selected + dir + targets.Count) % targets.Count;
        ScrollToSelected();
        canvas.Invalidate();
    }

    void StepCard(int dir)
    {
        if (cards.Count == 0) return;
        int at = Selected == null ? 0 : cards.IndexOf(Selected.Card);
        var next = cards[(at + dir + cards.Count) % cards.Count];
        selected = targets.FindIndex(t => t.Card == next && t.Win == null);
        ScrollToSelected();
        canvas.Invalidate();
    }

    void ScrollToSelected()
    {
        if (Selected == null || canvas.Height <= scroll.ClientSize.Height) return;
        var box = Selected.Card.Box;
        int view = -scroll.AutoScrollPosition.Y;
        if (box.Top - S(32) < view) scroll.AutoScrollPosition = new Point(0, Math.Max(0, box.Top - S(32)));
        else if (box.Bottom > view + scroll.ClientSize.Height) scroll.AutoScrollPosition = new Point(0, box.Bottom - scroll.ClientSize.Height + S(8));
    }

    // ---------- keyboard ----------

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (renaming != null)
        {
            if (keyData == Keys.Enter) { EndRename(true); return true; }
            if (keyData == Keys.Escape) { EndRename(false); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        switch (keyData)
        {
            case Keys.Escape:
                if (search.TextLength > 0) search.Clear(); else Close();
                return true;
            case Keys.Enter:
                if (Selected != null) Go(Selected.Card, Selected.Win);
                return true;
            case Keys.Down: Step(1); return true;
            case Keys.Up: Step(-1); return true;
            case Keys.Left when Query.Length == 0: StepCard(-1); return true;
            case Keys.Right when Query.Length == 0: StepCard(1); return true;
            case Keys.F2:
                if (Selected != null) BeginRename(Selected.Card);
                return true;
            case Keys.Tab:
            case Keys.Tab | Keys.Shift:
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ---------- mouse ----------

    Hit? HitAt(Point p)
    {
        for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].Area.Contains(p)) return hits[i];
        return null;
    }

    void OnCanvasMove(Point p)
    {
        if (Cursor.Position == lastMouse) return;   // the content moved under a still mouse: keep the keyboard selection
        lastMouse = Cursor.Position;
        var hit = HitAt(p);
        canvas.Cursor = hit == null ? Cursors.Default : Cursors.Hand;
        if (hit == null) return;
        int i = targets.FindIndex(t => t.Card == hit.Card && t.Win == hit.Win);
        if (i < 0 || i == selected) return;
        selected = i;
        canvas.Invalidate();
    }

    void OnCanvasClick(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (renaming != null) { EndRename(true); return; }   // finish the rename first
        var hit = HitAt(e.Location);
        if (hit == null) return;
        if (hit.Kind == HitKind.Rename) BeginRename(hit.Card); else Go(hit.Card, hit.Win);
    }

    void Go(Card card, WinView? win)
    {
        if (closing) return;
        closing = true;
        Hide();
        app.GoTo(card.Desk.Mon, card.Desk.Index, win?.Handle ?? IntPtr.Zero);
        Close();
    }

    // ---------- renaming ----------

    void BeginRename(Card card)
    {
        renaming = card;
        rename.Text = app.CustomName(card.Desk.Mon, card.Desk.Index) ?? "";
        rename.PlaceholderText = $"Desktop {card.Desk.Index}";
        rename.SetBounds(card.Box.X + S(8), card.Box.Y + S(6), card.Box.Width - S(16), rename.PreferredHeight);
        rename.Visible = true;
        rename.Focus();
        rename.SelectAll();
    }

    void EndRename(bool save)
    {
        var card = renaming;
        if (card == null) return;
        renaming = null;   // set first: hiding the box raises LostFocus again
        if (save)
        {
            app.RenameDesktop(card.Desk.Mon, card.Desk.Index, rename.Text);
            card.Desk.Label = app.DeskLabel(card.Desk.Mon, card.Desk.Index);
        }
        rename.Visible = false;
        if (!closing) search.Focus();
        canvas.Invalidate();
    }

    // ---------- painting ----------

    void PaintCards(Graphics g)
    {
        hits.Clear();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        foreach (var (area, text) in headings) TextRenderer.DrawText(g, text, bold, area, Muted, TextStyle);
        foreach (var c in cards) PaintCard(g, c);
    }

    void PaintCard(Graphics g, Card c)
    {
        var sel = Selected;
        bool cardSelected = sel != null && sel.Card == c && sel.Win == null;
        var box = new Rectangle(c.Box.X + 1, c.Box.Y + 1, c.Box.Width - 3, c.Box.Height - 3);
        using (var path = Rounded(box, S(8)))
        using (var fill = new SolidBrush(cardSelected ? CardHot : CardBack))
        using (var pen = new Pen(c.Desk.Current ? Accent : cardSelected ? Theme.Text : Edge, c.Desk.Current || cardSelected ? Math.Max(2, S(2)) : 1))
        {
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }
        hits.Add(new Hit(c.Box, c, null, HitKind.Desktop));

        var edit = new Rectangle(c.Box.Right - S(34), c.Box.Y + S(4), S(28), S(28));
        hits.Add(new Hit(edit, c, null, HitKind.Rename));
        TextRenderer.DrawText(g, "\u270E", symbol, edit, Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        string label = c.Desk.Current ? c.Desk.Label + "  (showing)" : c.Desk.Label;
        TextRenderer.DrawText(g, label, bold, new Rectangle(c.Box.X + S(10), c.Box.Y + S(4), edit.X - c.Box.X - S(12), S(28)), Theme.Text, TextStyle);

        var wins = c.Desk.Windows.Where(Matches).ToList();
        int y = c.Box.Y + HeaderH, x = c.Box.X + S(6), w = c.Box.Width - S(12);
        if (wins.Count == 0)
        {
            TextRenderer.DrawText(g, Query.Length == 0 ? "No windows" : "No match", Font, new Rectangle(x + S(6), y, w - S(6), RowH), Muted, TextStyle);
            return;
        }

        int rows = wins.Count > c.Capacity ? c.Capacity - 1 : wins.Count;   // the last row becomes "+N more"
        int at = sel != null && sel.Card == c && sel.Win != null ? wins.IndexOf(sel.Win) : -1;
        int first = at >= rows ? at - rows + 1 : 0;                         // keep the selected window in view
        int icon = S(16);
        for (int i = first; i < first + rows; i++, y += RowH)
        {
            var win = wins[i];
            var r = new Rectangle(x, y, w, RowH);
            hits.Add(new Hit(r, c, win, HitKind.Window));
            if (i == at)
            {
                using var p = Rounded(r, S(4));
                using var b = new SolidBrush(Accent);
                g.FillPath(b, p);
            }
            var ir = new Rectangle(x + S(6), y + (RowH - icon) / 2, icon, icon);
            if (win.Icon != null) g.DrawImage(win.Icon, ir);
            else
            {
                using var b = new SolidBrush(Muted);
                g.FillRectangle(b, ir);
            }
            TextRenderer.DrawText(g, win.Title, Font, new Rectangle(ir.Right + S(6), y, r.Right - ir.Right - S(10), RowH), i == at ? Color.White : Theme.Text, TextStyle);
        }
        if (wins.Count > rows)
            TextRenderer.DrawText(g, $"+{wins.Count - rows} more", Font, new Rectangle(x + S(6), y, w - S(6), RowH), Muted, TextStyle);
    }

    static GraphicsPath Rounded(Rectangle r, int radius)
    {
        int d = Math.Max(2, radius * 2);
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
