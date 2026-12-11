using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace Semaphore
{
    sealed partial class SettingsForm
    {
        // The use at API prices: whether the menu shows it, the prices of the models in the transcripts (each with where
        // it came from: the program, LiteLLM or you), loading them from LiteLLM, and the way to the statistics.
        void CostSection(FlowLayoutPanel p)
        {
            Section(p, Loc.T("sec.cost"), c =>
            {
                c.Controls.Add(Check(Loc.T("chk.cost.show"), cfg.CostShow, v => cfg.CostShow = v));
                c.Controls.Add(Check(Loc.T("chk.prices.auto"), cfg.PricesAuto, v => cfg.PricesAuto = v));
                // The list of models scrolls in a box of its own, under headings that stay put; the box is as high as
                // the window leaves free, so the page itself does not scroll (FitPriceArea).
                int sb = SystemInformation.VerticalScrollBarWidth;
                int inner = RowWidth - sb - Ui.S(8);
                var head = Column(RowWidth, Ui.Pad(0));
                c.Controls.Add(head);
                var area = new Panel { Width = RowWidth, Height = Ui.S(200), Margin = Ui.Pad(0), Tag = "price-area" };
                area.HorizontalScroll.Maximum = 0;
                area.HorizontalScroll.Enabled = false;
                area.HorizontalScroll.Visible = false;
                area.AutoScroll = true;
                Native.ThemeScrollBars(area);
                var table = Column(inner + Ui.S(6), Ui.Pad(0));
                area.Controls.Add(table);
                c.Controls.Add(area);
                c.Controls.Add(Note(Loc.T("prices.unit")));
                var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Ui.Pad(0, 6, 0, 0), MaximumSize = new Size(RowWidth, 0) };
                var load = new Button { Text = Loc.T("btn.prices.load"), AutoSize = true, Margin = Ui.Pad(3, 0, 8, 3) };
                var reset = new Button { Text = Loc.T("btn.prices.reset"), AutoSize = true, Margin = Ui.Pad(0, 0, 8, 3) };
                buttons.Controls.Add(load);
                buttons.Controls.Add(reset);
                // One line next to the buttons: when the prices last came from LiteLLM, or what a press just did.
                Label result = ResultLabel();
                result.Margin = Ui.Pad(0, 7, 0, 3);
                result.MaximumSize = new Size(RowWidth - buttons.GetPreferredSize(Size.Empty).Width - Ui.S(8), 0);
                buttons.Controls.Add(result);
                c.Controls.Add(buttons);

                // The rows are built again after a change of the prices, later than the card: with the card's width
                // taken now, and in the colours of the card.
                Control more = null;
                Action fill = null;
                fill = () =>
                {
                    table.SuspendLayout();
                    foreach (Control old in head.Controls.Cast<Control>().Concat(table.Controls.Cast<Control>()).ToList()) old.Dispose();
                    head.Controls.Clear();
                    table.Controls.Clear();
                    int saved = RowWidth;
                    RowWidth = inner;
                    try { BuildPriceRows(head, table, () => reset.Enabled = ApiPrices.AnyKept); }
                    finally { RowWidth = saved; }
                    table.ResumeLayout();
                    FitPriceArea(area, more);
                    reset.Enabled = ApiPrices.AnyKept;
                    Control card = table;
                    while (card != null && !(card is CardPanel)) card = card.Parent;
                    if (card != null) Theme.Apply(card);
                };
                fill();
                reset.Click += (s, e) =>
                {
                    ApiPrices.Clear();
                    cfg.PricesLoadedTicks = 0;
                    cfg.Save();
                    fill();
                    SetResult(result, Loc.T("prices.reset.done"), Palette.StatusOk);
                };
                // When the prices last came from LiteLLM, by the daily round or by the button.
                Func<string> loaded = () => cfg.PricesLoadedTicks > 0
                    ? Loc.T("prices.loaded", new DateTime(cfg.PricesLoadedTicks).ToString("g", Loc.Culture))
                    : Loc.T("prices.loaded.never");
                SetResult(result, loaded(), Theme.Muted);
                load.Click += (s, e) =>
                {
                    load.Enabled = false;
                    SetResult(result, Loc.T("prices.load.busy"), Theme.Muted);
                    app.LoadPricesNow((changed, error) =>
                    {
                        if (load.IsDisposed) return;
                        load.Enabled = true;
                        if (error != null) { SetResult(result, Loc.T("prices.load.failed", error), Palette.StatusError); return; }
                        fill();
                        SetResult(result, changed == 0 ? Loc.T("prices.load.same", loaded()) : Loc.T("prices.load.done", loaded(), changed), Palette.StatusOk);
                    });
                };

                // Where the loaded prices come from and where to check them, under More: the card stays short.
                more = Details(c, Note(Loc.T("prices.own")), Note(Loc.T("prices.source")),
                    WebLink(ApiPrices.LiteLlmPage.Replace("https://", ""), ApiPrices.LiteLlmPage),
                    Note(Loc.T("prices.check")),
                    WebLink(ApiPrices.AnthropicPage.Replace("https://", ""), ApiPrices.AnthropicPage));
                c.Controls.Add(StatsLink());
                // The list keeps its height when More opens or closes (room for More is kept from the start); only
                // another height of the window changes it.
                pageShown = () =>
                {
                    FitPriceArea(area, more);
                    int last = content.ClientSize.Height;
                    content.ClientSizeChanged += (s, e) =>
                    {
                        if (content.ClientSize.Height == last) return;
                        last = content.ClientSize.Height;
                        FitPriceArea(area, more);
                    };
                };
            });
        }

        static FlowLayoutPanel PageOf(Control c)
        {
            Control at = c;
            while (at != null && !(at is CardPanel)) at = at.Parent;
            return at == null ? null : at.Parent as FlowLayoutPanel;
        }

        // The list box of the prices gets the height the page leaves free with More open: all its rows if they fit,
        // otherwise what is left after the rest of the card, in whole rows, and never less than a few rows (then the
        // page scrolls, in a very small window). It does not change with More, so nothing on the page jumps. While the window measures its pages (FitContent) the page is not the one shown and the box keeps a
        // few rows, so the prices do not make the window taller than the other pages do.
        void FitPriceArea(Panel area, Control more)
        {
            if (area.IsDisposed || area.Controls.Count == 0) return;
            Control rows = area.Controls[0];
            int full = rows.GetPreferredSize(Size.Empty).Height + rows.Margin.Vertical;
            int least = Math.Min(full, Ui.S(32) * 5);
            FlowLayoutPanel pagePanel = PageOf(area);
            int height;
            if (pagePanel == null || pagePanel != content)
                height = Math.Min(full, Ui.S(32) * 6);
            else
            {
                pagePanel.PerformLayout();
                int bottom = 0;
                foreach (Control ctl in pagePanel.Controls)
                    if (ctl.Visible) bottom = Math.Max(bottom, ctl.Bottom + ctl.Margin.Bottom);
                int used = bottom - pagePanel.AutoScrollPosition.Y + pagePanel.Padding.Bottom;
                if (more != null && !more.Visible) used += more.GetPreferredSize(new Size(more.Width, 0)).Height + more.Margin.Vertical;
                int free = pagePanel.ClientSize.Height - (used - area.Height) - Ui.S(4);
                // Down to the end of the last row that fits whole, so no half row shows under the list at first.
                if (free < full)
                {
                    int whole = 0;
                    foreach (Control row in rows.Controls)
                    {
                        int end = row.Bottom + row.Margin.Bottom;
                        if (end <= free) whole = Math.Max(whole, end);
                    }
                    if (whole > 0) free = whole;
                }
                height = Math.Max(least, Math.Min(full, free));
            }
            if (height != area.Height) area.Height = height;
        }

        // "Usage statistics": the same window from the card of the limits and from this one.
        Control StatsLink()
        {
            var link = new LinkLabel
            {
                Text = Loc.T("link.stats"),
                AutoSize = true,
                LinkColor = Palette.Link,
                ActiveLinkColor = Palette.LinkActive,
                Margin = Ui.Pad(3, 10, 3, 4),
            };
            link.LinkClicked += (s, e) => app.ShowStats();
            return link;
        }

        // The headings go to head, which stays put; one row per model to table, which scrolls: first those of the transcripts of the last 30 days (and each one with a price typed in),
        // then the other models the program knows, newest first. The three prices that matter, editable, and where
        // they came from.
        void BuildPriceRows(FlowLayoutPanel head, FlowLayoutPanel table, Action changed)
        {
            var kept = ApiPrices.Kept();
            var models = PriceModels(app.Usage.SeenModels(), kept.Where(kv => kv.Value.Source == ApiPrices.FromYou).Select(kv => kv.Key));
            List<string> used = models.Key, others = models.Value;
            // The price columns are as wide as their longest heading ("Cache read"), at least as a number needs.
            int box = new[] { "prices.col.input", "prices.col.output", "prices.col.read" }
                .Max(k => TextRenderer.MeasureText(Loc.T(k), Font).Width) + Ui.S(6);
            box = Math.Max(Ui.S(62), box);
            int from = Ui.S(110);
            int name = RowWidth - 3 * (box + Ui.S(8)) - from - Ui.S(8);
            head.Controls.Add(PriceRow(name, box, from, new Label { Text = Loc.T("prices.col.model"), Tag = "muted" },
                Loc.T("prices.col.input"), Loc.T("prices.col.output"), Loc.T("prices.col.read"), Loc.T("prices.col.from")));
            CultureInfo culture = Loc.Culture;
            Action<string> group = text => table.Controls.Add(new Label
            {
                Text = text,
                AutoSize = true,
                Font = new Font(Font, FontStyle.Bold),
                Margin = Ui.Pad(3, 8, 3, 2),
            });
            group(Loc.T("prices.group.used"));
            if (used.Count == 0) table.Controls.Add(Note(Loc.T("prices.none")));
            foreach (string model in used) AddPriceRow(table, model, name, box, from, culture, changed);
            if (others.Count > 0) group(Loc.T("prices.group.other"));
            foreach (string model in others) AddPriceRow(table, model, name, box, from, culture, changed);
        }

        // The two parts of the list: the models used (and typed in), in name order; then the built-in ones not among
        // them, newest first. A dated name ("claude-haiku-4-5-20251001") counts as the model it extends.
        internal static KeyValuePair<List<string>, List<string>> PriceModels(IEnumerable<string> seen, IEnumerable<string> typed)
        {
            var used = seen.Concat(typed).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.Ordinal).ToList();
            var builtIn = ApiPrices.BuiltInModels.ToList();
            // The built-in model each used name gets its price from: its own name, or the longest one it extends
            // ("claude-opus-5-5-20261001" is "claude-opus-5-5", not "claude-opus-5").
            var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string u in used)
            {
                string match = builtIn.FirstOrDefault(m => m.Equals(u, StringComparison.OrdinalIgnoreCase))
                    ?? builtIn.Where(m => u.StartsWith(m + "-", StringComparison.OrdinalIgnoreCase)).OrderByDescending(m => m.Length).FirstOrDefault();
                if (match != null) covered.Add(match);
            }
            var others = builtIn.Where(m => !covered.Contains(m)).ToList();
            return new KeyValuePair<List<string>, List<string>>(used, others);
        }

        void AddPriceRow(FlowLayoutPanel table, string model, int name, int box, int from, CultureInfo culture, Action changed)
        {
            {
                ApiPrices.Price price = ApiPrices.For(model);
                var input = new TextBox { Width = box, TextAlign = HorizontalAlignment.Right };
                var output = new TextBox { Width = box, TextAlign = HorizontalAlignment.Right };
                var read = new TextBox { Width = box, TextAlign = HorizontalAlignment.Right };
                var origin = new Label { AutoSize = false, Width = from, Height = Ui.S(22), TextAlign = ContentAlignment.MiddleLeft, Tag = "keep" };
                var label = new Label { Text = model, AutoEllipsis = true, Tag = "keep" };
                if (price != null)
                {
                    input.Text = price.Input.ToString("0.###", culture);
                    output.Text = price.Output.ToString("0.###", culture);
                    read.Text = price.Reading.ToString("0.###", culture);
                }
                Action show = () =>
                {
                    ApiPrices.Price now = ApiPrices.For(model);
                    bool own = now != null && now.Source == ApiPrices.FromYou;
                    origin.Text = Origin(now);
                    origin.ForeColor = now == null ? Palette.StatusWarn : Theme.Muted;
                    label.ForeColor = now == null ? Palette.StatusWarn : Theme.Fore;
                    Font f = own ? new Font(Font, FontStyle.Bold) : Font;
                    input.Font = output.Font = read.Font = f;
                };
                show();
                Action save = () =>
                {
                    double? i = Number(input.Text), o = Number(output.Text), r = Number(read.Text);
                    input.ForeColor = i.HasValue && i > 0 ? Theme.Fore : Palette.StatusError;
                    output.ForeColor = o.HasValue && o > 0 ? Theme.Fore : Palette.StatusError;
                    bool readOk = read.Text.Trim().Length == 0 || r.HasValue;
                    read.ForeColor = readOk ? Theme.Fore : Palette.StatusError;
                    if (!(i > 0) || !(o > 0) || !readOk) return;
                    ApiPrices.Price now = ApiPrices.For(model);
                    var typed = new ApiPrices.Price { Input = i.Value, Output = o.Value, CacheRead = r, LongFrom = now != null ? now.LongFrom : 0, LongInput = now != null ? now.LongInput : null, LongOutput = now != null ? now.LongOutput : null };
                    if (now != null && now.SameAs(typed)) return;
                    ApiPrices.SetOwn(model, i.Value, o.Value, r);
                    show();
                    changed();
                };
                Autosave(input, _ => save());
                Autosave(output, _ => save());
                Autosave(read, _ => save());
                table.Controls.Add(PriceRow(name, box, from, label, input, output, read, origin));
            }
        }

        // "program", "LiteLLM, 29.10", "you", or "no price".
        static string Origin(ApiPrices.Price p)
        {
            if (p == null) return Loc.T("prices.from.none");
            if (p.Source == ApiPrices.FromYou) return Loc.T("prices.from.you");
            if (p.Source == ApiPrices.FromLiteLlm)
            {
                DateTime d;
                return DateTime.TryParseExact(p.Date ?? "", "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)
                    ? Loc.T("prices.from.litellm.on", d.ToString("dd.MM", CultureInfo.InvariantCulture)) : Loc.T("prices.from.litellm");
            }
            return Loc.T("prices.from.program");
        }

        // A price as typed: either decimal separator, nothing else.
        static double? Number(string text)
        {
            double v;
            string t = (text ?? "").Trim().Replace(',', '.');
            return t.Length > 0 && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 0 ? v : (double?)null;
        }

        Control PriceRow(int name, int box, int from, Control model, object input, object output, object read, object origin)
        {
            var row = new Panel { Width = RowWidth, Height = Ui.S(30), Margin = Ui.Pad(3, 1, 3, 1) };
            // The texts stand on the middle line of the fields.
            model.Left = 0; model.Top = Ui.S(4); model.Width = name; model.Height = Ui.S(24);
            var plain = model as Label;
            if (plain != null && !(input is string)) plain.TextAlign = ContentAlignment.MiddleLeft;
            row.Controls.Add(model);
            int x = name + Ui.S(8);
            foreach (object cell in new[] { input, output, read })
            {
                Control c = cell as Control ?? new Label { Text = (string)cell, Width = box, Height = Ui.S(22), TextAlign = ContentAlignment.BottomRight, Tag = "muted" };
                c.Left = x; c.Top = Ui.S(4);
                if (c is Label) c.Top = Ui.S(6);
                row.Controls.Add(c);
                x += box + Ui.S(8);
            }
            Control o = origin as Control ?? new Label { Text = (string)origin, Width = from, Height = Ui.S(22), TextAlign = ContentAlignment.BottomLeft, Tag = "muted" };
            o.Left = x; o.Top = origin is string ? Ui.S(6) : Ui.S(4);
            if (!(origin is string)) o.Height = Ui.S(24);
            row.Controls.Add(o);
            return row;
        }
    }
}
