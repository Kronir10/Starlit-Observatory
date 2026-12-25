// Starlit Observatory - sorting the tables by a click on a column, and filtering them by typing.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Observatory
{
    public class Order        // By: 0 the name, 1 the word beside it, 2 and up the amounts
    {
        public int By; public bool Down; readonly string name; readonly int by0;
        public Order(string setting, int by) { name = setting; by0 = By = by; Down = by > 1; string[] p = Settings.Get(name, "").Split(','); int b; if (p.Length == 2 && int.TryParse(p[0], out b) && b >= 0 && b <= 4) { By = b; Down = p[1] == "down"; } }
        public void Click(int column) { if (By == column) Down = !Down; else { By = column; Down = column > 1; } Settings.Set(name, By + "," + (Down ? "down" : "up")); }        // names start at A, amounts at the biggest
        double Amount(Row r, int which) { return which == 2 ? r.A : which == 3 ? r.B : r.C; }
        public List<Row> Sort(IEnumerable<Row> rows)        // equal ones stay in the usual order: the biggest amount first, then by name
        {
            IOrderedEnumerable<Row> o; StringComparer words = StringComparer.CurrentCultureIgnoreCase; Func<Row, string> word = r => (By == 0 ? r.Short0 ?? r.App : r.Drive0 ?? r.Drive) ?? "";
            if (By < 2) o = Down ? rows.OrderByDescending(word, words) : rows.OrderBy(word, words); else o = Down ? rows.OrderByDescending(r => Amount(r, By)) : rows.OrderBy(r => Amount(r, By));
            return o.ThenByDescending(r => Amount(r, by0)).ThenBy(r => r.App ?? "", words).ToList();
        }
        public static bool Has(string text, string typed) { return typed.Length == 0 || text != null && typed.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).All(w => text.IndexOf(w, StringComparison.CurrentCultureIgnoreCase) >= 0); }        // every word somewhere in it
    }

    public partial class Hub
    {
        readonly Order orderApps = new Order("sort.apps", 2), orderFiles = new Order("sort.files", 2), orderCard = new Order("sort.vram", 2); string findWrites = "", findCard = ""; bool toTop;
        void TablesSetUp()
        {
            Heads(orderApps, "Apps", new int[] { 0, 1, 2, 3 }, Table); Heads(orderFiles, "Files", new int[] { 0, 1, 2 }, FileRows); Heads(orderCard, "Card", new int[] { 0, 2, 3, 4 }, CardPage);
            Find("FindWrites", delegate(string s) { findWrites = s; Table(); }); Find("FindCard", delegate(string s) { findCard = s; CardPage(); });
        }
        // The headers are buttons named Head + table + column, each with an arrow named Arrow + table + column.
        void Heads(Order order, string table, int[] columns, Action redraw)
        {
            Action arrows = delegate { foreach (int c in columns) { Path a = Get<Path>("Arrow" + table + c); bool on = order.By == c; a.Visibility = on ? Visibility.Visible : Visibility.Hidden; a.RenderTransform = new ScaleTransform(1, order.Down ? 1 : -1); AutomationProperties.SetHelpText(Get<Button>("Head" + table + c), !on ? "sort by this" : c < 2 ? order.Down ? "sorted Z to A" : "sorted A to Z" : order.Down ? "biggest first" : "smallest first"); } };
            foreach (int c in columns) { int mine = c; Get<Button>("Head" + table + c).Click += delegate { order.Click(mine); arrows(); toTop = true; try { redraw(); } finally { toTop = false; } }; } arrows();
        }
        void Find(string name, Action<string> changed)
        {
            TextBox t = Get<TextBox>(name); t.TextChanged += delegate { toTop = true; try { changed(t.Text.Trim()); } finally { toTop = false; } }; t.PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape && t.Text.Length > 0) { t.Clear(); e.Handled = true; } };
            t.ApplyTemplate(); Button x = t.Template.FindName("Clear", t) as Button; if (x != null) x.Click += delegate { t.Clear(); t.Focus(); };
        }
    }
}
