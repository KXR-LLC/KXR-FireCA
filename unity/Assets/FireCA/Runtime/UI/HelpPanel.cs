using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UIElements;

namespace FireCA
{
    /// <summary>One topic of the help document: a title and the lines of the topic.</summary>
    public sealed class HelpTopic
    {
        public string Title;
        public readonly List<string> Lines = new List<string>();
    }

    /// <summary>
    /// The help document of the app (docs/decisions.md, decision D41). The text is the file
    /// Assets/FireCA/Resources/FireCAHelp.md. The file uses a small part of Markdown: a line "# " starts a topic,
    /// a line "## " is a heading, "- " and "1. " are list items, a line that starts with "|" is a table row, and
    /// a paragraph that starts with "**Note:**" is a note. A table cell of the form {Name} shows the icon
    /// UiIcon.Name.
    /// </summary>
    public static class HelpDocument
    {
        public const string ResourceName = "FireCAHelp";

        public static List<HelpTopic> Load()
        {
            var asset = Resources.Load<TextAsset>(ResourceName);
            return Parse(asset != null ? asset.text : "");
        }

        public static List<HelpTopic> Parse(string text)
        {
            var topics = new List<HelpTopic>();
            HelpTopic topic = null;
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.TrimEnd();
                if (line.StartsWith("# "))
                {
                    topic = new HelpTopic { Title = line.Substring(2).Trim() };
                    topics.Add(topic);
                }
                else topic?.Lines.Add(line);
            }
            return topics;
        }

        /// <summary>The cells of a table row.</summary>
        public static string[] Cells(string line)
        {
            string[] cells = line.Trim().Trim('|').Split('|');
            for (int k = 0; k < cells.Length; k++) cells[k] = cells[k].Trim();
            return cells;
        }

        /// <summary>The path of the icon of a table cell of the form {Name}, or null.</summary>
        public static string IconPath(string cell)
        {
            if (cell.Length < 3 || cell[0] != '{' || cell[cell.Length - 1] != '}') return null;
            FieldInfo field = typeof(UiIcon).GetField(cell.Substring(1, cell.Length - 2), BindingFlags.Public | BindingFlags.Static);
            return field != null && field.FieldType == typeof(string) ? (string)field.GetRawConstantValue() : null;
        }

        /// <summary>True when a cell has the form {Name}.</summary>
        public static bool IsIconCell(string cell) => cell.Length >= 3 && cell[0] == '{' && cell[cell.Length - 1] == '}';
    }

    /// <summary>
    /// The Help Panel: the list of the topics at the left, and the selected topic at the right. The help button of
    /// the Tool Bar and the F1 key open the panel.
    /// </summary>
    sealed class HelpPanelUi
    {
        static readonly Regex Bold = new Regex(@"\*\*(.+?)\*\*");

        public readonly VisualElement Root;
        readonly List<HelpTopic> _topics;
        readonly List<VisualElement> _rows = new List<VisualElement>();
        readonly UiScroll _page, _list;
        readonly Action<bool> _onOpenChanged;

        public bool Open => Root.style.display == DisplayStyle.Flex;
        public int Selected { get; private set; } = -1;
        public IReadOnlyList<HelpTopic> Topics => _topics;
        /// <summary>The count of table cells of the form {Name} that name no icon, in the topics on show so far.</summary>
        public int MissingIcons { get; private set; }

        public HelpPanelUi(Action<bool> onOpenChanged)
        {
            _onOpenChanged = onOpenChanged;
            _topics = HelpDocument.Load();
            Root = UiStyle.Box("fc-card", "fc-help-panel");
            Root.name = "help-panel";
            Root.style.display = DisplayStyle.None;

            var head = UiStyle.Box("fc-panel-head");
            head.Add(UiStyle.Text_("Help", "fc-bold", "fc-panel-title"));
            var close = UiStyle.Box("fc-close");
            close.name = "help-close";
            close.Add(new UiIcon(UiIcon.Close, 20f, UiStyle.DimText));
            close.AddManipulator(new Clickable(() => SetOpen(false)));
            head.Add(close);
            Root.Add(head);

            var body = UiStyle.Box("fc-help-body");
            var list = new UiScroll { name = "help-topics" };
            _list = list;
            list.AddToClassList("fc-help-topics");
            for (int k = 0; k < _topics.Count; k++)
            {
                int index = k;
                var row = UiStyle.Box("fc-help-topic");
                row.name = "help-topic";
                var title = UiStyle.Text_(_topics[k].Title);
                title.pickingMode = PickingMode.Ignore;
                row.Add(title);
                row.AddManipulator(new Clickable(() => Select(index)));
                _rows.Add(row);
                list.Content.Add(row);
            }
            body.Add(list);
            _page = new UiScroll { name = "help-page" };
            _page.Content.AddToClassList("fc-help-page");
            body.Add(_page);
            Root.Add(body);

            if (_topics.Count == 0) _page.Content.Add(UiStyle.Text_("The help document is missing.", "fc-help-p"));
            else Select(0);
        }

        public void SetOpen(bool open)
        {
            if (open == Open) return;
            Root.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            if (open) Root.BringToFront();
            _onOpenChanged?.Invoke(open);
        }

        public void Select(int index)
        {
            if (index < 0 || index >= _topics.Count) return;
            Selected = index;
            for (int k = 0; k < _rows.Count; k++) _rows[k].EnableInClassList("fc-help-topic--on", k == index);
            _page.Content.Clear();
            _page.ScrollTo(0f);
            Render(_topics[index], _page.Content);
        }

        /// <summary>Moves the selected topic by a part of the height of the page (1 is one page down).</summary>
        public float ScrollOffset => _page.Offset;

        /// <summary>The mouse wheel scrolls the part of the Help Panel under the pointer.</summary>
        public void Wheel(Vector2 panelPosition, float notches)
        {
            if (!Open || notches == 0f) return;
            if (!_page.Wheel(panelPosition, notches)) _list.Wheel(panelPosition, notches);
        }
        public void ScrollPages(float pages) => _page.ScrollTo(_page.Offset + pages * _page.layout.height * 0.9f);

        // Bold text of the document is bold text of the label. The code marks have no effect on the look.
        static string Inline(string text) => Bold.Replace(text, "<b>$1</b>").Replace("`", "");

        static bool IsListItem(string line, out string marker, out string text)
        {
            marker = text = null;
            if (line.StartsWith("- ")) { marker = "•"; text = line.Substring(2); return true; }
            int dot = line.IndexOf(". ", StringComparison.Ordinal);
            if (dot > 0 && dot <= 2 && int.TryParse(line.Substring(0, dot), out int number))
            {
                marker = number + ".";
                text = line.Substring(dot + 2);
                return true;
            }
            return false;
        }

        void Render(HelpTopic topic, VisualElement page)
        {
            page.Add(UiStyle.Text_(topic.Title, "fc-bold", "fc-help-h1"));
            List<string> lines = topic.Lines;
            int k = 0;
            while (k < lines.Count)
            {
                string line = lines[k];
                if (line.Length == 0) { k++; continue; }
                if (line.StartsWith("## "))
                {
                    page.Add(UiStyle.Text_(line.Substring(3).Trim(), "fc-bold", "fc-help-h2"));
                    k++;
                }
                else if (line.StartsWith("|"))
                {
                    var rows = new List<string[]>();
                    for (; k < lines.Count && lines[k].StartsWith("|"); k++)
                    {
                        string[] cells = HelpDocument.Cells(lines[k]);
                        // The rule under the head row of a Markdown table is not a row.
                        if (cells.Length > 0 && cells[0].Length > 0 && cells[0].Trim('-', ':').Length == 0) continue;
                        rows.Add(cells);
                    }
                    page.Add(Table(rows));
                }
                else if (IsListItem(line, out string marker, out string itemText))
                {
                    var item = UiStyle.Box("fc-help-item");
                    item.Add(UiStyle.Text_(marker, "fc-bold", "fc-help-marker"));
                    item.Add(UiStyle.Text_(Inline(itemText), "fc-help-item-text"));
                    page.Add(item);
                    k++;
                }
                else
                {
                    // A paragraph is each line up to an empty line or to a line of another kind.
                    string text = line;
                    for (k++; k < lines.Count && lines[k].Length > 0 && !lines[k].StartsWith("|") && !lines[k].StartsWith("## ")
                        && !IsListItem(lines[k], out _, out _); k++) text += " " + lines[k];
                    if (text.StartsWith("**Note:**"))
                    {
                        var note = UiStyle.Box("fc-help-note");
                        note.Add(UiStyle.Text_(Inline(text), "fc-help-note-text"));
                        page.Add(note);
                    }
                    else page.Add(UiStyle.Text_(Inline(text), "fc-help-p"));
                }
            }
        }

        // The widths of the text columns of a table, as parts of the free width.
        static readonly float[][] Weights =
        {
            new[] { 1f }, new[] { 3f, 7f }, new[] { 2.4f, 4f, 5.6f }, new[] { 2f, 3f, 3f, 4f },
        };

        VisualElement Table(List<string[]> rows)
        {
            var table = UiStyle.Box("fc-help-table");
            if (rows.Count == 0) return table;
            int columns = rows[0].Length;
            // A column is an icon column when its first body cell has the form {Name}.
            var iconColumn = new bool[columns];
            int textColumns = 0;
            for (int c = 0; c < columns; c++)
            {
                iconColumn[c] = rows.Count > 1 && c < rows[1].Length && HelpDocument.IsIconCell(rows[1][c]);
                if (!iconColumn[c]) textColumns++;
            }
            float[] weights = Weights[Mathf.Clamp(textColumns, 1, Weights.Length) - 1];
            for (int r = 0; r < rows.Count; r++)
            {
                var row = UiStyle.Box("fc-help-tr");
                if (r == 0) row.AddToClassList("fc-help-tr--head");
                int textIndex = 0;
                for (int c = 0; c < columns; c++)
                {
                    string cell = c < rows[r].Length ? rows[r][c] : "";
                    if (iconColumn[c])
                    {
                        var box = UiStyle.Box("fc-help-td-icon");
                        if (r > 0)
                        {
                            string path = HelpDocument.IconPath(cell);
                            if (path != null) box.Add(new UiIcon(path, 20f, UiStyle.Wind));
                            else MissingIcons++;
                        }
                        row.Add(box);
                        continue;
                    }
                    Label label = r == 0 ? UiStyle.Text_(cell.ToUpperInvariant(), "fc-caps", "fc-help-td") : UiStyle.Text_(Inline(cell), "fc-help-td");
                    label.style.flexGrow = weights[Mathf.Min(textIndex, weights.Length - 1)];
                    textIndex++;
                    row.Add(label);
                }
                table.Add(row);
            }
            return table;
        }
    }
}
