using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    /// <summary>
    /// 团结引擎 Hub（纯 C# / GDI+ 绘制）：
    /// 项目列表 → 新项目（2D / 3D）→ 创建项目 → 进入编辑器主界面
    /// </summary>
    public class HubForm : Form
    {
        private enum Page { Projects, New }

        private sealed class ProjectItem
        {
            public string Name;
            public string Path;
            public string Modified;
            public string Version;
        }

        private sealed class Hit
        {
            public string Key;
            public string Text;
            public string Hint;
            public string Badge;
            public bool Active;
            public Rectangle Rect;
        }

        // ---------------- 配色（对照 Hub 参考截图） ----------------
        private static readonly Color Bg = Color.FromArgb(28, 28, 29);
        private static readonly Color SidebarBg = Color.FromArgb(27, 27, 28);
        private static readonly Color TitleBg = Color.FromArgb(32, 32, 33);
        private static readonly Color LineC = Color.FromArgb(51, 51, 54);
        private static readonly Color LineSoft = Color.FromArgb(43, 43, 45);
        private static readonly Color TextC = Color.FromArgb(230, 230, 230);
        private static readonly Color DimC = Color.FromArgb(154, 154, 157);
        private static readonly Color MuteC = Color.FromArgb(111, 111, 115);
        private static readonly Color HoverC = Color.FromArgb(42, 42, 44);
        private static readonly Color ActiveC = Color.FromArgb(48, 48, 50);
        private static readonly Color InputBg = Color.FromArgb(42, 42, 44);
        private static readonly Color Mint = Color.FromArgb(62, 217, 160);
        private static readonly Color MintDark = Color.FromArgb(47, 174, 134);
        private static readonly Color MintBorder = Color.FromArgb(53, 184, 145);
        private static readonly Color MenuBg = Color.FromArgb(43, 43, 46);

        // ---------------- 字体 ----------------
        private readonly Font _fTitle = new Font("Microsoft YaHei", 9f);
        private readonly Font _fBody = new Font("Microsoft YaHei", 9f);
        private readonly Font _fSmall = new Font("Microsoft YaHei", 8.25f);
        private readonly Font _fTiny = new Font("Microsoft YaHei", 7.5f);
        private readonly Font _fH1 = new Font("Microsoft YaHei", 13f, FontStyle.Bold);
        private readonly Font _fH2 = new Font("Microsoft YaHei", 10f, FontStyle.Bold);

        private const TextFormatFlags TFLeft = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                                               TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        private const TextFormatFlags TFRight = TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                                                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;

        // ---------------- 状态 ----------------
        private Page _page = Page.Projects;
        private readonly List<ProjectItem> _projects = new List<ProjectItem>();
        private string _selTpl = "2D";
        private TextBox _txtName;
        private TextBox _txtPath;
        private bool _cloud;
        private bool _agree;
        private string _hover = "";
        private int _selectedRow = -1;

        private bool _menuOpen;
        private int _menuIndex = -1;
        private bool _confirmOpen;
        private int _confirmIndex = -1;

        // ---------------- 布局 ----------------
        private Rectangle _rTitle, _rMin, _rMax, _rClose, _rSide, _rMain;
        private Rectangle _rNewBtn, _rAddBtn, _rClock, _rUpgrade, _rBell, _rUser;
        private Rectangle _rTableHead;
        private Rectangle _rBack, _rVerBox, _rSearch, _rFilter;
        private Rectangle _rTpl2D, _rTpl3D;
        private Rectangle _rBanner, _rNameInput, _rPathInput, _rPathBrowse, _rCloudChk, _rAgreeChk, _rCreate, _rDetail;
        private Rectangle _rMenu, _rDialog, _rCancel, _rOk;

        private readonly List<Hit> _nav = new List<Hit>();
        private readonly List<Hit> _ws = new List<Hit>();
        private readonly List<Rectangle> _rowRects = new List<Rectangle>();
        private readonly List<Rectangle> _actRects = new List<Rectangle>();
        private readonly Rectangle[] _menuItems = new Rectangle[3];

        public HubForm()
        {
            InitializeComponent();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1440, 900);
            MinimumSize = new Size(1100, 680);
            DoubleBuffered = true;
            KeyPreview = true;
            Text = "团结引擎 Hub";

            LoadProjects();

            _txtName = CreateInput("My Project (5)");
            _txtPath = CreateInput(@"C:\Users\Administrator");
            _txtName.KeyDown += InputKeyDown;
            _txtPath.KeyDown += InputKeyDown;

            RecalcLayout();
        }

        private TextBox CreateInput(string value)
        {
            var t = new TextBox
            {
                Text = value,
                BorderStyle = BorderStyle.None,
                BackColor = InputBg,
                ForeColor = TextC,
                Font = _fBody,
                Visible = false
            };
            Controls.Add(t);
            return t;
        }

        private void InputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                CreateProject();
            }
        }

        // ---------------- 项目列表持久化（%LOCALAPPDATA%\TuanjieHubCSharp\projects.txt） ----------------

        private static string HubDataDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TuanjieHubCSharp"); }
        }

        private static string ProjectsFile
        {
            get { return Path.Combine(HubDataDir, "projects.txt"); }
        }

        private void LoadProjects()
        {
            bool firstRun = !File.Exists(ProjectsFile);
            try
            {
                if (!firstRun)
                {
                    foreach (string line in File.ReadAllLines(ProjectsFile, Encoding.UTF8))
                    {
                        if (string.IsNullOrEmpty(line)) continue;
                        string[] parts = line.Split('\t');
                        if (parts.Length < 2 || parts[0].Length == 0) continue;
                        _projects.Add(new ProjectItem
                        {
                            Name = parts[0],
                            Path = parts[1],
                            Modified = RelativeTime(parts[1]),
                            Version = parts.Length > 2 ? parts[2] : "1.1.1"
                        });
                    }
                }
            }
            catch
            {
            }

            if (firstRun) ImportExistingProjects();

            if (_projects.Count == 0)
            {
                _projects.Add(new ProjectItem { Name = "My Project (4)", Path = @"C:\Users\Administrator\My Project (4)", Modified = "33分钟前", Version = "1.11.1" });
                _projects.Add(new ProjectItem { Name = "My Project", Path = @"C:\Users\Administrator\My Project", Modified = "14小时前", Version = "1.11.1" });
            }
            SaveProjects();
        }

        /// <summary>首次运行：把本编辑器在各常用目录下创建过的工程补回列表，避免“重启后项目不见了”。</summary>
        private void ImportExistingProjects()
        {
            var found = new List<ProjectItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] roots =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };

            foreach (string root in roots)
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                string[] dirs;
                try { dirs = Directory.GetDirectories(root); }
                catch { continue; }

                foreach (string dir in dirs)
                {
                    if (!seen.Add(dir)) continue;
                    // 只导入本编辑器（1.1.1）创建的工程，不混入官方 Hub 的工程
                    if (ReadProjectVersionOrNull(dir) != "1.1.1") continue;
                    found.Add(new ProjectItem
                    {
                        Name = Path.GetFileName(dir),
                        Path = dir,
                        Modified = RelativeTime(dir),
                        Version = "1.1.1"
                    });
                }
            }

            found.Sort(delegate (ProjectItem a, ProjectItem b)
            {
                DateTime ta = DateTime.MinValue, tb = DateTime.MinValue;
                try { ta = Directory.GetLastWriteTime(a.Path); } catch { }
                try { tb = Directory.GetLastWriteTime(b.Path); } catch { }
                return tb.CompareTo(ta);
            });

            foreach (var p in found) _projects.Add(p);
        }

        private void SaveProjects()
        {
            try
            {
                Directory.CreateDirectory(HubDataDir);
                var sb = new StringBuilder();
                foreach (var p in _projects)
                    sb.Append(p.Name).Append('\t').Append(p.Path).Append('\t').Append(p.Version).Append("\r\n");
                File.WriteAllText(ProjectsFile, sb.ToString(), new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        private static string RelativeTime(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return "";
                TimeSpan d = DateTime.Now - Directory.GetLastWriteTime(dir);
                if (d.TotalMinutes < 1) return "刚刚";
                if (d.TotalHours < 1) return (int)d.TotalMinutes + "分钟前";
                if (d.TotalDays < 1) return (int)d.TotalHours + "小时前";
                return (int)d.TotalDays + "天前";
            }
            catch
            {
                return "";
            }
        }

        private void InitializeComponent()
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.Font;
            Name = "HubForm";
            ResumeLayout(false);
        }

        private float ScaleFactor
        {
            get
            {
                float s = DeviceDpi / 96f;
                return s <= 0 ? 1f : s;
            }
        }

        private int Px(int v) { return (int)Math.Round(v * ScaleFactor); }

        // ================================ 布局 ================================

        private void RecalcLayout()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w <= 0 || h <= 0) return;

            int titleH = Px(32);
            _rTitle = new Rectangle(0, 0, w, titleH);
            int bw = Px(46);
            _rClose = new Rectangle(w - bw, 0, bw, titleH);
            _rMax = new Rectangle(w - bw * 2, 0, bw, titleH);
            _rMin = new Rectangle(w - bw * 3, 0, bw, titleH);

            int sideW = Px(232);
            _rSide = new Rectangle(0, titleH, sideW, h - titleH);
            _rMain = new Rectangle(sideW, titleH, w - sideW, h - titleH);

            BuildSidebar();

            if (_page == Page.Projects) BuildProjectsPage();
            else BuildNewPage();

            bool showInputs = _page == Page.New;
            if (_txtName != null)
            {
                _txtName.Visible = showInputs;
                if (showInputs) _txtName.Bounds = Inner(_rNameInput);
                _txtPath.Visible = showInputs;
                if (showInputs) _txtPath.Bounds = Inner(new Rectangle(_rPathInput.X, _rPathInput.Y, _rPathInput.Width - Px(32), _rPathInput.Height));
            }
        }

        private Rectangle Inner(Rectangle r)
        {
            return new Rectangle(r.X + Px(9), r.Y + Px(6), Math.Max(10, r.Width - Px(30)), Math.Max(10, r.Height - Px(11)));
        }

        private void BuildSidebar()
        {
            _nav.Clear();
            _ws.Clear();

            int x = _rSide.Left + Px(8);
            int y = _rSide.Top + Px(10);
            _rClock = new Rectangle(x + Px(124), y, Px(86), Px(24));
            y += Px(42);

            AddNav("nav:newChat", "新建会话", "Ctrl N", null, false, x, ref y);
            AddNav("nav:tasks", "定时任务", null, null, false, x, ref y);
            AddNav("nav:projects", "项目", null, null, true, x, ref y);
            AddNav("nav:market", "市场", null, null, false, x, ref y);
            AddNav("nav:ai", "AI资产生成", null, null, false, x, ref y);
            AddNav("nav:ideas", "灵感中心", null, "赢积分", false, x, ref y);

            y += Px(16);
            y += Px(24); // 工作区标题

            AddWs("ws:0", "My Project (4)", "2d", x, ref y);
            AddWs("ws:1", "My Project", "23h", x, ref y);
            AddWs("ws:2", "My Project (66)", null, x, ref y);
            AddWs("ws:3", "默认", null, x, ref y);
            AddWs("ws:open", "打开工作区", null, x, ref y);

            _rUpgrade = new Rectangle(_rSide.Left + Px(12), _rSide.Bottom - Px(96), _rSide.Width - Px(24), Px(34));
            _rUser = new Rectangle(_rSide.Left + Px(12), _rSide.Bottom - Px(52), Px(120), Px(40));
            _rBell = new Rectangle(_rSide.Right - Px(40), _rSide.Bottom - Px(46), Px(26), Px(26));
        }

        private void AddNav(string key, string text, string hint, string badge, bool active, int x, ref int y)
        {
            _nav.Add(new Hit
            {
                Key = key,
                Text = text,
                Hint = hint,
                Badge = badge,
                Active = active,
                Rect = new Rectangle(x, y, _rSide.Width - Px(16), Px(32))
            });
            y += Px(32);
        }

        private void AddWs(string key, string text, string hint, int x, ref int y)
        {
            _ws.Add(new Hit
            {
                Key = key,
                Text = text,
                Hint = hint,
                Rect = new Rectangle(x, y, _rSide.Width - Px(16), Px(30))
            });
            y += Px(30);
        }

        private void BuildProjectsPage()
        {
            int px = _rMain.Left + Px(22);
            int top = _rMain.Top + Px(18);

            _rNewBtn = new Rectangle(_rMain.Right - Px(22) - Px(96), top, Px(96), Px(32));
            _rAddBtn = new Rectangle(_rNewBtn.Left - Px(8) - Px(70), top, Px(70), Px(32));
            int iconY = top + Px(3);
            _rFilter = new Rectangle(_rAddBtn.Left - Px(10) - Px(26), iconY, Px(26), Px(26));
            _rSearch = new Rectangle(_rFilter.Left - Px(4) - Px(26), iconY, Px(26), Px(26));

            int tableTop = top + Px(52);
            _rTableHead = new Rectangle(px, tableTop, _rMain.Width - Px(44), Px(34));

            _rowRects.Clear();
            _actRects.Clear();
            int rowY = _rTableHead.Bottom;
            for (int i = 0; i < _projects.Count; i++)
            {
                var r = new Rectangle(px, rowY, _rTableHead.Width, Px(54));
                _rowRects.Add(r);
                _actRects.Add(new Rectangle(r.Right - Px(34), r.Top + Px(15), Px(28), Px(24)));
                rowY += Px(54);
            }
        }

        private void BuildNewPage()
        {
            int px = _rMain.Left + Px(22);
            int top = _rMain.Top + Px(16);

            _rBack = new Rectangle(px, top, Px(26), Px(26));

            int rowY = top + Px(42);
            _rVerBox = new Rectangle(px + Px(82), rowY, Px(170), Px(30));
            _rFilter = new Rectangle(_rMain.Right - Px(22) - Px(84), rowY, Px(84), Px(30));
            _rSearch = new Rectangle(_rFilter.Left - Px(8) - Px(200), rowY, Px(200), Px(30));

            int gridTop = rowY + Px(46);
            int card = Px(150);
            _rTpl2D = new Rectangle(px, gridTop, card, card);
            _rTpl3D = new Rectangle(px + card + Px(12), gridTop, card, card);

            int panelW = Px(300);
            int colX = _rMain.Right - Px(22) - panelW;
            _rBanner = new Rectangle(colX, _rMain.Top + Px(16), panelW, Px(110));

            int ty = _rBanner.Bottom + Px(10);
            _rDetail = new Rectangle(colX, ty + Px(52), Px(92), Px(22));

            int formY = _rDetail.Bottom + Px(10);
            _rNameInput = new Rectangle(colX, formY + Px(78), panelW, Px(30));
            _rPathInput = new Rectangle(colX, formY + Px(136), panelW, Px(30));
            _rPathBrowse = new Rectangle(_rPathInput.Right - Px(30), _rPathInput.Top + Px(3), Px(26), Px(24));
            _rCloudChk = new Rectangle(colX, formY + Px(198), Px(14), Px(14));
            _rAgreeChk = new Rectangle(colX, formY + Px(224), Px(14), Px(14));

            _rCreate = new Rectangle(colX, _rMain.Bottom - Px(56), panelW, Px(38));
        }

        // ================================ 绘制 ================================

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            PaintTitleBar(g);
            PaintSidebar(g);

            if (_page == Page.Projects) PaintProjectsPage(g);
            else PaintNewPage(g);

            if (_menuOpen) PaintRowMenu(g);
            if (_confirmOpen) PaintConfirm(g);
        }

        private void PaintTitleBar(Graphics g)
        {
            using (var b = new SolidBrush(TitleBg)) g.FillRectangle(b, _rTitle);
            using (var p = new Pen(LineC)) g.DrawLine(p, 0, _rTitle.Bottom - 1, ClientSize.Width, _rTitle.Bottom - 1);

            FillRound(g, new Rectangle(Px(12), Px(9), Px(15), Px(15)), Px(4), Mint);
            DrawStr(g, "团结引擎 Hub", _fTitle, TextC, new Rectangle(Px(34), 0, Px(300), _rTitle.Height), TFLeft);

            PaintWinButton(g, _rMin, "min");
            PaintWinButton(g, _rMax, "max");
            PaintWinButton(g, _rClose, "close");
        }

        private void PaintWinButton(Graphics g, Rectangle r, string kind)
        {
            bool hover = _hover == "win:" + kind;
            if (hover)
            {
                using (var b = new SolidBrush(kind == "close" ? Color.FromArgb(196, 43, 28) : HoverC))
                    g.FillRectangle(b, r);
            }

            var c = hover && kind == "close" ? Color.White : DimC;
            using (var p = new Pen(c, 1.2f))
            {
                int cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2;
                if (kind == "min") g.DrawLine(p, cx - 5, cy + 4, cx + 5, cy + 4);
                else if (kind == "max") g.DrawRectangle(p, cx - 5, cy - 4, 10, 9);
                else
                {
                    g.DrawLine(p, cx - 5, cy - 5, cx + 5, cy + 5);
                    g.DrawLine(p, cx + 5, cy - 5, cx - 5, cy + 5);
                }
            }
        }

        private void PaintSidebar(Graphics g)
        {
            using (var b = new SolidBrush(SidebarBg)) g.FillRectangle(b, _rSide);
            using (var p = new Pen(Color.FromArgb(17, 17, 17))) g.DrawLine(p, _rSide.Right - 1, _rSide.Top, _rSide.Right - 1, _rSide.Bottom);

            // 顶部小图标行 + 计时胶囊
            int ix = _rSide.Left + Px(12);
            int iy = _rSide.Top + Px(12);
            Icons.Draw(g, IconKind.Plus, new Rectangle(ix, iy, Px(16), Px(16)), DimC);
            Icons.Draw(g, IconKind.ChevronLeft, new Rectangle(ix + Px(28), iy, Px(16), Px(16)), MuteC);
            Icons.Draw(g, IconKind.ChevronRight, new Rectangle(ix + Px(52), iy, Px(16), Px(16)), MuteC);
            Icons.Draw(g, IconKind.Search, new Rectangle(ix + Px(78), iy, Px(16), Px(16)), DimC);

            FillRound(g, _rClock, Px(6), Color.FromArgb(36, 36, 38));
            DrawStr(g, "48:16:12", _fSmall, Mint, _rClock, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            // 导航
            foreach (var it in _nav)
            {
                bool hover = _hover == it.Key;
                if (it.Active || hover)
                    FillRound(g, it.Rect, Px(6), it.Active ? ActiveC : HoverC);

                Color c = it.Active ? Color.White : Color.FromArgb(207, 207, 209);
                var iconRect = new Rectangle(it.Rect.Left + Px(10), it.Rect.Top + Px(8), Px(16), Px(16));
                Icons.Draw(g, NavIcon(it.Key), iconRect, c);

                DrawStr(g, it.Text, _fBody, c,
                    new Rectangle(it.Rect.Left + Px(34), it.Rect.Top, it.Rect.Width - Px(90), it.Rect.Height), TFLeft);

                if (!string.IsNullOrEmpty(it.Hint))
                    DrawStr(g, it.Hint, _fTiny, MuteC,
                        new Rectangle(it.Rect.Right - Px(64), it.Rect.Top, Px(54), it.Rect.Height), TFRight);

                if (!string.IsNullOrEmpty(it.Badge))
                {
                    var br = new Rectangle(it.Rect.Right - Px(56), it.Rect.Top + Px(8), Px(46), Px(17));
                    FillRound(g, br, Px(9), Color.FromArgb(30, 59, 47));
                    DrawStr(g, it.Badge, _fTiny, Color.FromArgb(95, 224, 173), br,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }

            // 工作区标题
            int headerY = (_ws.Count > 0 ? _ws[0].Rect.Top : _rSide.Top) - Px(24);
            DrawStr(g, "工作区", _fSmall, DimC,
                new Rectangle(_rSide.Left + Px(16), headerY, Px(120), Px(22)), TFLeft);

            foreach (var it in _ws)
            {
                bool hover = _hover == it.Key;
                if (hover) FillRound(g, it.Rect, Px(6), HoverC);

                var iconRect = new Rectangle(it.Rect.Left + Px(8), it.Rect.Top + Px(7), Px(15), Px(15));
                Icons.Draw(g, it.Key == "ws:open" ? IconKind.Folder : IconKind.Cube, iconRect, DimC);

                DrawStr(g, it.Text, _fSmall, Color.FromArgb(210, 210, 212),
                    new Rectangle(it.Rect.Left + Px(30), it.Rect.Top, it.Rect.Width - Px(60), it.Rect.Height), TFLeft);

                if (!string.IsNullOrEmpty(it.Hint))
                    DrawStr(g, it.Hint, _fTiny, MuteC,
                        new Rectangle(it.Rect.Right - Px(34), it.Rect.Top, Px(26), it.Rect.Height), TFRight);
            }

            // 升级套餐
            FillRoundGradient(g, _rUpgrade, Px(8), Color.FromArgb(47, 174, 134), Color.FromArgb(39, 154, 118));
            StrokeRound(g, _rUpgrade, Px(8), MintBorder, 1f);
            DrawStr(g, "升级套餐", _fSmall, Color.FromArgb(234, 255, 247), _rUpgrade,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            // 用户行
            var av = new Rectangle(_rSide.Left + Px(12), _rUser.Top + Px(4), Px(30), Px(30));
            using (var b = new SolidBrush(Color.FromArgb(58, 58, 61))) g.FillEllipse(b, av);
            DrawStr(g, "A", _fSmall, TextC, av, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            DrawStr(g, "ABCnjamin", _fSmall, TextC,
                new Rectangle(av.Right + Px(8), _rUser.Top + Px(2), Px(70), Px(18)), TFLeft);
            var plan = new Rectangle(av.Right + Px(74), _rUser.Top + Px(3), Px(34), Px(15));
            FillRound(g, plan, Px(7), Color.FromArgb(46, 74, 63));
            DrawStr(g, "Free", _fTiny, Color.FromArgb(120, 220, 180), plan,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            Icons.Draw(g, IconKind.Bell, _rBell, DimC);
        }

        private static IconKind NavIcon(string key)
        {
            switch (key)
            {
                case "nav:newChat": return IconKind.Plus;
                case "nav:tasks": return IconKind.Frame;
                case "nav:projects": return IconKind.Folder;
                case "nav:market": return IconKind.GridView;
                case "nav:ai": return IconKind.Star;
                default: return IconKind.Star;
            }
        }

        private void PaintProjectsPage(Graphics g)
        {
            DrawStr(g, "项目", _fH1, TextC,
                new Rectangle(_rMain.Left + Px(22), _rMain.Top + Px(14), Px(200), Px(32)), TFLeft);

            bool hov = _hover == "project:search";
            if (hov) FillRound(g, _rSearch, Px(6), HoverC);
            Icons.Draw(g, IconKind.Search, Inflate(_rSearch, Px(-5)), hov ? TextC : DimC);

            hov = _hover == "project:filter";
            if (hov) FillRound(g, _rFilter, Px(6), HoverC);
            Icons.Draw(g, IconKind.Sort, Inflate(_rFilter, Px(-5)), hov ? TextC : DimC);

            hov = _hover == "project:add";
            if (hov) FillRound(g, _rAddBtn, Px(6), HoverC);
            StrokeRound(g, _rAddBtn, Px(6), LineC, 1f);
            DrawStr(g, "添加", _fSmall, Color.FromArgb(210, 210, 212), _rAddBtn,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            bool nh = _hover == "project:new";
            FillRoundGradient(g, _rNewBtn, Px(6),
                nh ? Color.FromArgb(72, 230, 175) : Mint, MintDark);
            DrawStr(g, "+  新项目", _fSmall, Color.FromArgb(10, 40, 30), _rNewBtn,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            // 表头
            using (var p = new Pen(LineSoft)) g.DrawLine(p, _rTableHead.Left, _rTableHead.Bottom - 1, _rTableHead.Right, _rTableHead.Bottom - 1);
            int lead = Px(34);
            int actW = Px(40);
            int modW = Px(150);
            int verW = Px(120);
            int nameX = _rTableHead.Left + lead * 5;
            int nameW = _rTableHead.Right - actW - verW - modW - nameX;

            DrawStr(g, "名称", _fSmall, MuteC,
                new Rectangle(nameX, _rTableHead.Top, nameW, _rTableHead.Height), TFLeft);
            DrawStr(g, "修改于 ↑", _fSmall, MuteC,
                new Rectangle(nameX + nameW, _rTableHead.Top, modW, _rTableHead.Height), TFLeft);
            DrawStr(g, "编辑器版本", _fSmall, MuteC,
                new Rectangle(nameX + nameW + modW, _rTableHead.Top, verW, _rTableHead.Height), TFLeft);
            Icons.Draw(g, IconKind.Frame, new Rectangle(_rTableHead.Right - Px(26), _rTableHead.Top + Px(9), Px(15), Px(15)), MuteC);

            // 行
            for (int i = 0; i < _rowRects.Count && i < _projects.Count; i++)
            {
                var r = _rowRects[i];
                if (i == _selectedRow) using (var b = new SolidBrush(ActiveC)) g.FillRectangle(b, r);
                else if (_hover == "row:" + i) using (var b = new SolidBrush(HoverC)) g.FillRectangle(b, r);
                using (var p = new Pen(Color.FromArgb(43, 43, 45))) g.DrawLine(p, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);

                for (int c = 0; c < 5; c++)
                {
                    var cell = new Rectangle(r.Left + lead * c, r.Top, lead, r.Height);
                    var ic = Inflate(cell, Px(-9));
                    if (c == 0) Icons.Draw(g, IconKind.ChevronRight, ic, MuteC);
                    else if (c == 1) Icons.Draw(g, IconKind.Star, ic, MuteC);
                    else if (c == 2) DrawCloud(g, ic, MuteC);
                    else if (c == 3) DrawRefresh(g, ic, MuteC);
                }

                var p0 = _projects[i];
                var folder = new Rectangle(nameX, r.Top + Px(15), Px(22), Px(22));
                Icons.Draw(g, IconKind.Folder, folder, Color.FromArgb(154, 160, 166));

                DrawStr(g, p0.Name, _fBody, Color.FromArgb(236, 236, 238),
                    new Rectangle(nameX + Px(30), r.Top + Px(8), nameW - Px(36), Px(20)), TFLeft);
                DrawStr(g, p0.Path, _fTiny, MuteC,
                    new Rectangle(nameX + Px(30), r.Top + Px(27), nameW - Px(36), Px(18)), TFLeft);

                DrawStr(g, p0.Modified, _fSmall, Color.FromArgb(200, 200, 202),
                    new Rectangle(nameX + nameW, r.Top, modW - Px(16), r.Height), TFLeft);
                DrawStr(g, p0.Version, _fSmall, Color.FromArgb(200, 200, 202),
                    new Rectangle(nameX + nameW + modW, r.Top, verW - Px(16), r.Height), TFLeft);

                var ar = _actRects[i];
                bool ah = _hover == "act:" + i;
                if (ah) FillRound(g, ar, Px(5), Color.FromArgb(58, 58, 61));
                Color dotC = ah ? TextC : DimC;
                using (var b = new SolidBrush(dotC))
                {
                    int cy = ar.Top + ar.Height / 2;
                    g.FillEllipse(b, ar.Left + Px(8), cy - Px(1), Px(3), Px(3));
                    g.FillEllipse(b, ar.Left + Px(13), cy - Px(1), Px(3), Px(3));
                    g.FillEllipse(b, ar.Left + Px(18), cy - Px(1), Px(3), Px(3));
                }
            }
        }

        private void PaintNewPage(Graphics g)
        {
            bool backHover = _hover == "new:back";
            if (backHover) FillRound(g, _rBack, Px(6), HoverC);
            Icons.Draw(g, IconKind.ChevronLeft, Inflate(_rBack, Px(-5)), Color.FromArgb(207, 207, 209));
            DrawStr(g, "新项目", _fH2, TextC,
                new Rectangle(_rBack.Right + Px(10), _rBack.Top - Px(2), Px(200), Px(30)), TFLeft);

            DrawStr(g, "编辑器版本 *", _fSmall, DimC,
                new Rectangle(_rMain.Left + Px(22), _rVerBox.Top, Px(80), _rVerBox.Height), TFLeft);
            FillRound(g, _rVerBox, Px(6), InputBg);
            StrokeRound(g, _rVerBox, Px(6), LineC, 1f);
            Icons.Draw(g, IconKind.Cube, new Rectangle(_rVerBox.Left + Px(9), _rVerBox.Top + Px(8), Px(14), Px(14)), DimC);
            DrawStr(g, "1.11.1", _fSmall, TextC,
                new Rectangle(_rVerBox.Left + Px(28), _rVerBox.Top, Px(100), _rVerBox.Height), TFLeft);
            Icons.Draw(g, IconKind.ChevronDown, new Rectangle(_rVerBox.Right - Px(22), _rVerBox.Top + Px(10), Px(12), Px(12)), MuteC);

            FillRound(g, _rSearch, Px(6), InputBg);
            StrokeRound(g, _rSearch, Px(6), LineC, 1f);
            Icons.Draw(g, IconKind.Search, new Rectangle(_rSearch.Left + Px(9), _rSearch.Top + Px(8), Px(14), Px(14)), MuteC);
            DrawStr(g, "搜索", _fSmall, MuteC,
                new Rectangle(_rSearch.Left + Px(28), _rSearch.Top, _rSearch.Width - Px(34), _rSearch.Height), TFLeft);

            FillRound(g, _rFilter, Px(6), InputBg);
            StrokeRound(g, _rFilter, Px(6), LineC, 1f);
            DrawStr(g, "全部", _fSmall, TextC,
                new Rectangle(_rFilter.Left + Px(12), _rFilter.Top, Px(50), _rFilter.Height), TFLeft);
            Icons.Draw(g, IconKind.ChevronDown, new Rectangle(_rFilter.Right - Px(20), _rFilter.Top + Px(10), Px(12), Px(12)), MuteC);

            // 模板卡片
            PaintTemplateCard(g, _rTpl2D, "2D", false);
            PaintTemplateCard(g, _rTpl3D, "3D", true);

            // 右侧创建面板
            bool is3D = _selTpl == "3D";
            var bannerTop = is3D ? Color.FromArgb(31, 191, 154) : Color.FromArgb(125, 112, 242);
            var bannerBottom = is3D ? Color.FromArgb(15, 143, 122) : Color.FromArgb(90, 79, 214);
            FillRoundGradient(g, _rBanner, Px(8), bannerTop, bannerBottom);
            var bigIcon = new Rectangle(_rBanner.Left + _rBanner.Width / 2 - Px(24), _rBanner.Top + Px(30), Px(48), Px(48));
            if (is3D) DrawCube(g, bigIcon, Color.White);
            else
            {
                using (var p = new Pen(Color.White, Px(3)))
                    g.DrawRectangle(p, bigIcon.Left + Px(10), bigIcon.Top + Px(8), Px(28), Px(28));
            }

            int ty = _rBanner.Bottom + Px(10);
            DrawStr(g, _selTpl, _fH2, TextC,
                new Rectangle(_rBanner.Left, ty, _rBanner.Width, Px(24)), TFLeft);
            string desc = is3D
                ? "Configured for 3D apps, including settings for lighting, cameras, and 3D physics."
                : "Configured for 2D apps, including settings for textures, sprites, scenes, lighting, and cameras.";
            DrawStr(g, desc, _fTiny, DimC,
                new Rectangle(_rBanner.Left, ty + Px(24), _rBanner.Width, Px(32)), TextFormatFlags.Left | TextFormatFlags.WordBreak);

            if (_hover == "new:detail") FillRound(g, _rDetail, Px(5), HoverC);
            Icons.Draw(g, IconKind.Star, new Rectangle(_rDetail.Left, _rDetail.Top + Px(5), Px(13), Px(13)), Mint);
            DrawStr(g, "查看详情", _fSmall, Mint,
                new Rectangle(_rDetail.Left + Px(18), _rDetail.Top, Px(80), _rDetail.Height), TFLeft);

            int formY = _rDetail.Bottom + Px(10);
            DrawStr(g, "编辑器版本", _fSmall, DimC,
                new Rectangle(_rNameInput.Left, formY, Px(120), Px(20)), TFLeft);
            var ver2 = new Rectangle(_rNameInput.Left, formY + Px(20), Px(150), Px(26));
            FillRound(g, ver2, Px(5), InputBg);
            StrokeRound(g, ver2, Px(5), LineC, 1f);
            DrawStr(g, "1.11.1", _fSmall, TextC, new Rectangle(ver2.Left + Px(10), ver2.Top, Px(90), ver2.Height), TFLeft);
            Icons.Draw(g, IconKind.ChevronDown, new Rectangle(ver2.Right - Px(20), ver2.Top + Px(8), Px(12), Px(12)), MuteC);

            DrawStr(g, "项目名称", _fSmall, DimC,
                new Rectangle(_rNameInput.Left, _rNameInput.Top - Px(20), Px(120), Px(18)), TFLeft);
            FillRound(g, _rNameInput, Px(6), InputBg);
            StrokeRound(g, _rNameInput, Px(6), _txtName.Focused ? Mint : LineC, _txtName.Focused ? 1.5f : 1f);

            DrawStr(g, "位置", _fSmall, DimC,
                new Rectangle(_rPathInput.Left, _rPathInput.Top - Px(20), Px(120), Px(18)), TFLeft);
            FillRound(g, _rPathInput, Px(6), InputBg);
            StrokeRound(g, _rPathInput, Px(6), _txtPath.Focused ? Mint : LineC, _txtPath.Focused ? 1.5f : 1f);
            if (_hover == "new:browse") FillRound(g, _rPathBrowse, Px(5), HoverC);
            Icons.Draw(g, IconKind.Folder, Inflate(_rPathBrowse, Px(-4)), DimC);

            PaintCheck(g, _rCloudChk, _cloud, "启用游戏云服务");
            PaintCheck(g, _rAgreeChk, _agree, "为使用团结云开发功能，我已阅读并同意《团结云服务协议》和《隐私政策》。");

            bool ch = _hover == "new:create";
            FillRoundGradient(g, _rCreate, Px(8),
                ch ? Color.FromArgb(72, 230, 175) : Mint, MintDark);
            DrawStr(g, "+  创建项目", _fBody, Color.FromArgb(10, 40, 30), _rCreate,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private void PaintTemplateCard(Graphics g, Rectangle r, string name, bool is3D)
        {
            bool selected = _selTpl == name;
            var top = is3D ? Color.FromArgb(31, 191, 154) : Color.FromArgb(125, 112, 242);
            var bottom = is3D ? Color.FromArgb(15, 143, 122) : Color.FromArgb(90, 79, 214);
            FillRoundGradient(g, r, Px(8), top, bottom);

            if (selected)
                StrokeRound(g, r, Px(8), Mint, Px(2));
            else if (_hover == "tpl:" + name)
                StrokeRound(g, r, Px(8), Color.FromArgb(90, 90, 96), 1f);

            // 左上角小网格标记
            Icons.Draw(g, IconKind.GridView, new Rectangle(r.Left + Px(8), r.Top + Px(8), Px(12), Px(12)),
                Color.FromArgb(230, 255, 255, 255));

            var icon = new Rectangle(r.Left + r.Width / 2 - Px(22), r.Top + r.Height / 2 - Px(30), Px(44), Px(44));
            if (is3D) DrawCube(g, icon, Color.White);
            else
            {
                using (var p = new Pen(Color.White, (int)Math.Round(2.5f * ScaleFactor)))
                    g.DrawRectangle(p, icon.Left + Px(9), icon.Top + Px(7), Px(26), Px(26));
            }

            DrawStr(g, name, _fBody, Color.White,
                new Rectangle(r.Left + Px(8), r.Bottom - Px(26), r.Width - Px(16), Px(20)), TFLeft);
        }

        private void PaintCheck(Graphics g, Rectangle box, bool on, string label)
        {
            var b = new Rectangle(box.Left, box.Top, Px(14), Px(14));
            FillRound(g, b, Px(3), on ? Mint : Color.FromArgb(42, 42, 44));
            StrokeRound(g, b, Px(3), on ? Mint : Color.FromArgb(88, 88, 92), 1f);
            if (on)
            {
                using (var p = new Pen(Color.FromArgb(12, 40, 30), 1.8f))
                {
                    g.DrawLine(p, b.Left + Px(3), b.Top + Px(7), b.Left + Px(6), b.Top + Px(10));
                    g.DrawLine(p, b.Left + Px(6), b.Top + Px(10), b.Left + Px(11), b.Top + Px(4));
                }
            }
            DrawStr(g, label, _fSmall, Color.FromArgb(190, 190, 194),
                new Rectangle(b.Right + Px(8), b.Top - Px(3), Px(280), Px(20)), TFLeft);
        }

        private void PaintRowMenu(Graphics g)
        {
            FillRound(g, _rMenu, Px(8), MenuBg);
            StrokeRound(g, _rMenu, Px(8), Color.FromArgb(71, 71, 75), 1f);

            PaintMenuItem(g, 0, IconKind.Frame, "在资源管理器中显示", false);
            PaintMenuItem(g, 1, IconKind.Plus, "添加命令行参数", false);

            int sepY = _menuItems[1].Bottom + Px(4);
            using (var p = new Pen(Color.FromArgb(61, 61, 65))) g.DrawLine(p, _rMenu.Left + Px(8), sepY, _rMenu.Right - Px(8), sepY);

            PaintMenuItem(g, 2, IconKind.Close, "从列表中移除项目", false);
        }

        private void PaintMenuItem(Graphics g, int i, IconKind icon, string label, bool danger)
        {
            var r = _menuItems[i];
            bool hover = _hover == "menu:" + i;
            if (hover) FillRound(g, r, Px(5), Color.FromArgb(58, 58, 62));
            Icons.Draw(g, icon, new Rectangle(r.Left + Px(9), r.Top + Px(7), Px(14), Px(14)), Color.FromArgb(168, 173, 182));
            DrawStr(g, label, _fSmall, danger ? Color.FromArgb(196, 43, 28) : Color.FromArgb(226, 226, 228),
                new Rectangle(r.Left + Px(30), r.Top, r.Width - Px(36), r.Height), TFLeft);
        }

        private void PaintConfirm(Graphics g)
        {
            using (var b = new SolidBrush(Color.FromArgb(115, 0, 0, 0)))
                g.FillRectangle(b, 0, 0, ClientSize.Width, ClientSize.Height);

            FillRound(g, _rDialog, Px(10), Color.FromArgb(43, 43, 46));
            StrokeRound(g, _rDialog, Px(10), Color.FromArgb(70, 70, 74), 1f);

            DrawStr(g, "从列表中移除项目", _fH2, Color.FromArgb(240, 240, 242),
                new Rectangle(_rDialog.Left + Px(20), _rDialog.Top + Px(16), _rDialog.Width - Px(40), Px(24)), TFLeft);
            DrawStr(g, "如果从列表中移除 " + ConfirmName() + "，文件将保存在您的磁盘上。", _fSmall,
                Color.FromArgb(182, 182, 186),
                new Rectangle(_rDialog.Left + Px(20), _rDialog.Top + Px(44), _rDialog.Width - Px(40), Px(44)),
                TextFormatFlags.Left | TextFormatFlags.WordBreak);

            bool ch = _hover == "dlg:cancel";
            FillRound(g, _rCancel, Px(6), ch ? Color.FromArgb(69, 69, 73) : Color.FromArgb(58, 58, 62));
            StrokeRound(g, _rCancel, Px(6), Color.FromArgb(75, 75, 80), 1f);
            DrawStr(g, "取消", _fSmall, Color.FromArgb(228, 228, 230), _rCancel,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            bool oh = _hover == "dlg:ok";
            FillRoundGradient(g, _rOk, Px(6),
                oh ? Color.FromArgb(72, 230, 175) : Mint, MintDark);
            DrawStr(g, "移除项目", _fSmall, Color.FromArgb(10, 40, 30), _rOk,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private string ConfirmName()
        {
            if (_confirmIndex >= 0 && _confirmIndex < _projects.Count) return _projects[_confirmIndex].Name;
            return "";
        }

        // ================================ 基础绘制工具 ================================

        private static Rectangle Inflate(Rectangle r, int d)
        {
            return new Rectangle(r.Left - d, r.Top - d, Math.Max(1, r.Width + d * 2), Math.Max(1, r.Height + d * 2));
        }

        private void FillRound(Graphics g, Rectangle r, int radius, Color c)
        {
            using (var p = Theme.RoundRect(r, radius))
            using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        private void FillRoundGradient(Graphics g, Rectangle r, int radius, Color from, Color to)
        {
            using (var p = Theme.RoundRect(r, radius))
            using (var b = new LinearGradientBrush(r, from, to, LinearGradientMode.Vertical))
                g.FillPath(b, p);
        }

        private void StrokeRound(Graphics g, Rectangle r, int radius, Color c, float width)
        {
            using (var p = Theme.RoundRect(r, radius))
            using (var pen = new Pen(c, width)) g.DrawPath(pen, p);
        }

        private static void DrawStr(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, s, f, r, c, flags);
        }

        private static void DrawCloud(Graphics g, Rectangle r, Color c)
        {
            using (var p = new Pen(c, 1.2f))
            {
                g.DrawArc(p, r.Left + 1, r.Top + 4, r.Width - 4, r.Height - 5, 180, 200);
                g.DrawArc(p, r.Left + r.Width / 2 - 2, r.Top + 1, r.Width - 6, r.Height - 3, 210, 200);
                g.DrawLine(p, r.Left + 2, r.Bottom - 3, r.Right - 4, r.Bottom - 3);
            }
        }

        private static void DrawRefresh(Graphics g, Rectangle r, Color c)
        {
            using (var p = new Pen(c, 1.2f))
            {
                g.DrawArc(p, r.Left + 2, r.Top + 2, r.Width - 4, r.Height - 4, 40, 280);
                g.DrawLine(p, r.Right - 6, r.Top + 1, r.Right - 6, r.Top + 5);
                g.DrawLine(p, r.Right - 6, r.Top + 5, r.Right - 2, r.Top + 5);
            }
        }

        private static void DrawCube(Graphics g, Rectangle r, Color color)
        {
            float cx = r.Left + r.Width / 2f;
            float top = r.Top;
            float w = r.Width * 0.5f;
            float h = r.Height * 0.5f;

            PointF pTop = new PointF(cx, top);
            PointF pRightTop = new PointF(cx + w, top + h * 0.5f);
            PointF pLeftTop = new PointF(cx - w, top + h * 0.5f);
            PointF pCenter = new PointF(cx, top + h);
            PointF pBottom = new PointF(cx, top + h * 2f);
            PointF pLeftBottom = new PointF(cx - w, top + h * 1.5f);
            PointF pRightBottom = new PointF(cx + w, top + h * 1.5f);

            using (var b = new SolidBrush(color))
            {
                g.FillPolygon(b, new[] { pTop, pRightTop, pCenter, pLeftTop });
                g.FillPolygon(b, new[] { pLeftTop, pCenter, pBottom, pLeftBottom });
                g.FillPolygon(b, new[] { pRightTop, pCenter, pBottom, pRightBottom });
            }
        }

        // ================================ 命中测试 ================================

        private string HitKeyAt(Point p)
        {
            if (_confirmOpen)
            {
                if (_rCancel.Contains(p)) return "dlg:cancel";
                if (_rOk.Contains(p)) return "dlg:ok";
                return "";
            }
            if (_menuOpen)
            {
                for (int i = 0; i < _menuItems.Length; i++)
                    if (_menuItems[i].Contains(p)) return "menu:" + i;
                return "";
            }

            if (p.Y < _rTitle.Bottom)
            {
                if (_rClose.Contains(p)) return "win:close";
                if (_rMax.Contains(p)) return "win:max";
                if (_rMin.Contains(p)) return "win:min";
                return "";
            }

            if (_rSide.Contains(p))
            {
                foreach (var it in _nav) if (it.Rect.Contains(p)) return it.Key;
                foreach (var it in _ws) if (it.Rect.Contains(p)) return it.Key;
                if (_rUpgrade.Contains(p)) return "side:upgrade";
                if (_rBell.Contains(p)) return "side:bell";
                return "";
            }

            if (_page == Page.Projects)
            {
                if (_rNewBtn.Contains(p)) return "project:new";
                if (_rAddBtn.Contains(p)) return "project:add";
                if (_rSearch.Contains(p)) return "project:search";
                if (_rFilter.Contains(p)) return "project:filter";
                for (int i = 0; i < _actRects.Count; i++) if (_actRects[i].Contains(p)) return "act:" + i;
                for (int i = 0; i < _rowRects.Count; i++) if (_rowRects[i].Contains(p)) return "row:" + i;
                return "";
            }

            if (_rBack.Contains(p)) return "new:back";
            if (_rTpl2D.Contains(p)) return "tpl:2D";
            if (_rTpl3D.Contains(p)) return "tpl:3D";
            if (_rDetail.Contains(p)) return "new:detail";
            if (_rPathBrowse.Contains(p)) return "new:browse";
            if (_rCloudChk.Contains(p) || Inflate(_rCloudChk, Px(6)).Contains(p)) return "chk:cloud";
            if (_rAgreeChk.Contains(p) || Inflate(_rAgreeChk, Px(6)).Contains(p)) return "chk:agree";
            if (_rCreate.Contains(p)) return "new:create";
            return "";
        }

        private static bool IsInteractive(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            return key.StartsWith("win:") || key.StartsWith("nav:") || key.StartsWith("ws:") ||
                   key.StartsWith("project:") || key.StartsWith("row:") || key.StartsWith("act:") ||
                   key.StartsWith("tpl:") || key.StartsWith("new:") || key.StartsWith("chk:") ||
                   key.StartsWith("dlg:") || key.StartsWith("menu:") ||
                   key == "side:upgrade" || key == "side:bell";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string key = HitKeyAt(e.Location);
            if (key != _hover)
            {
                _hover = key;
                Cursor = IsInteractive(key) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover.Length > 0)
            {
                _hover = "";
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            string key = HitKeyAt(e.Location);

            // 弹层优先
            if (_confirmOpen)
            {
                if (key == "dlg:ok") DoRemoveProject(_confirmIndex);
                else if (key == "dlg:cancel" || !_rDialog.Contains(e.Location)) CloseConfirm();
                return;
            }
            if (_menuOpen)
            {
                if (key == "menu:0") ShowInExplorer(_menuIndex);
                else if (key == "menu:1") { }
                else if (key == "menu:2") OpenConfirm(_menuIndex);
                if (key.StartsWith("menu:") || !_rMenu.Contains(e.Location))
                {
                    if (!(key == "menu:2")) _menuOpen = false;
                }
                Invalidate();
                return;
            }

            if (key == "win:min") { WindowState = FormWindowState.Minimized; return; }
            if (key == "win:max")
            {
                if (WindowState == FormWindowState.Maximized)
                {
                    WindowState = FormWindowState.Normal;
                    ClientSize = new Size(1440, 900);
                }
                else { MaximizedBounds = Screen.FromControl(this).WorkingArea; WindowState = FormWindowState.Maximized; }
                RecalcLayout();
                return;
            }
            if (key == "win:close") { Close(); return; }

            if (key.StartsWith("row:"))
            {
                _selectedRow = int.Parse(key.Substring(4));
                Invalidate();
                return;
            }
            if (key.StartsWith("act:"))
            {
                OpenRowMenu(int.Parse(key.Substring(4)), e.Location);
                Invalidate();
                return;
            }

            if (_page == Page.Projects)
            {
                if (key == "project:new")
                {
                    _txtName.Text = NextProjectName();
                    _selTpl = "2D";
                    _page = Page.New;
                    _hover = "";
                    RecalcLayout();
                    Invalidate();
                    return;
                }
                if (key == "project:add")
                {
                    AddExistingProject();
                    return;
                }
                return;
            }
            switch (key)
            {
                case "new:back":
                    _page = Page.Projects;
                    _hover = "";
                    RecalcLayout();
                    Invalidate();
                    return;
                case "tpl:2D":
                case "tpl:3D":
                    _selTpl = key == "tpl:3D" ? "3D" : "2D";
                    Invalidate();
                    return;
                case "new:browse":
                    BrowseFolder();
                    return;
                case "chk:cloud":
                    _cloud = !_cloud;
                    Invalidate();
                    return;
                case "chk:agree":
                    _agree = !_agree;
                    Invalidate();
                    return;
                case "new:create":
                    CreateProject();
                    return;
            }

            Invalidate();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (_page != Page.Projects || _menuOpen || _confirmOpen) return;
            string key = HitKeyAt(e.Location);
            if (key.StartsWith("row:"))
            {
                var proj = _projects[int.Parse(key.Substring(4))];
                OpenEditor(proj.Name, proj.Path);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                if (_confirmOpen) { CloseConfirm(); return; }
                if (_menuOpen) { _menuOpen = false; Invalidate(); return; }
                Invalidate();
                return;
            }

            if (e.KeyCode == Keys.Enter && _page == Page.New)
            {
                CreateProject();
                e.Handled = true;
            }
        }

        // ================================ 弹层 / 动作 ================================

        private void OpenRowMenu(int index, Point anchor)
        {
            _menuOpen = true;
            _menuIndex = index;

            int w = Px(210), itemH = Px(30), sepH = Px(9), pad = Px(5);
            int h = pad * 2 + itemH * 3 + sepH;
            int x = Math.Max(Px(8), Math.Min(anchor.X - w + Px(28), ClientSize.Width - w - Px(8)));
            int y = Math.Max(Px(8), Math.Min(anchor.Y + Px(6), ClientSize.Height - h - Px(8)));
            _rMenu = new Rectangle(x, y, w, h);

            int iy = y + pad;
            _menuItems[0] = new Rectangle(x + pad, iy, w - pad * 2, itemH); iy += itemH;
            _menuItems[1] = new Rectangle(x + pad, iy, w - pad * 2, itemH); iy += itemH + sepH;
            _menuItems[2] = new Rectangle(x + pad, iy, w - pad * 2, itemH);
        }

        private void ShowInExplorer(int index)
        {
            _menuOpen = false;
            try
            {
                if (index >= 0 && index < _projects.Count)
                {
                    string p = _projects[index].Path;
                    if (Directory.Exists(p)) Process.Start("explorer.exe", "\"" + p + "\"");
                    else Process.Start("explorer.exe", "/select,\"" + p + "\"");
                }
            }
            catch { }
            Invalidate();
        }

        private void OpenConfirm(int index)
        {
            _menuOpen = false;
            _confirmOpen = true;
            _confirmIndex = index;

            int w = Px(404), h = Px(176);
            _rDialog = new Rectangle((ClientSize.Width - w) / 2, (ClientSize.Height - h) / 2, w, h);
            _rOk = new Rectangle(_rDialog.Right - Px(16) - Px(90), _rDialog.Bottom - Px(16) - Px(30), Px(90), Px(30));
            _rCancel = new Rectangle(_rOk.Left - Px(8) - Px(74), _rOk.Top, Px(74), Px(30));
        }

        private void CloseConfirm()
        {
            _confirmOpen = false;
            _confirmIndex = -1;
            Invalidate();
        }

        private void DoRemoveProject(int index)
        {
            if (index >= 0 && index < _projects.Count) _projects.RemoveAt(index);
            SaveProjects();
            _selectedRow = -1;
            CloseConfirm();
            RecalcLayout();
            Invalidate();
        }

        private string NextProjectName()
        {
            int max = 3;
            foreach (var p in _projects)
            {
                string n = p.Name ?? "";
                int l = n.LastIndexOf('('), r = n.LastIndexOf(')');
                if (l >= 0 && r > l)
                {
                    int v;
                    if (int.TryParse(n.Substring(l + 1, r - l - 1), out v) && v > max) max = v;
                }
            }
            return "My Project (" + (max + 1) + ")";
        }

        private void AddExistingProject()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择已存在的项目文件夹";
                dlg.ShowNewFolderButton = false;
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                dlg.SelectedPath = Directory.Exists(home)
                    ? home
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                string dir = dlg.SelectedPath;
                if (!File.Exists(Path.Combine(dir, "ProjectSettings", "ProjectVersion.txt")) &&
                    !Directory.Exists(Path.Combine(dir, "Assets")))
                {
                    MessageBox.Show(this, "该文件夹不是有效的项目（缺少 Assets 或 ProjectSettings 目录）。",
                        "添加项目", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                foreach (var p in _projects)
                {
                    if (string.Equals(p.Path, dir, StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show(this, "该位置的项目已在列表中。", "添加项目", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                }

                var info = new DirectoryInfo(dir);
                _projects.Insert(0, new ProjectItem
                {
                    Name = info.Name,
                    Path = dir,
                    Modified = RelativeTime(dir),
                    Version = ReadProjectVersion(dir)
                });
                SaveProjects();
                _selectedRow = -1;
                RecalcLayout();
                Invalidate();
            }
        }

        private static string ReadProjectVersionOrNull(string dir)
        {
            try
            {
                string f = Path.Combine(dir, "ProjectSettings", "ProjectVersion.txt");
                if (!File.Exists(f)) return null;
                foreach (string line in File.ReadAllLines(f))
                {
                    if (line.StartsWith("m_EditorVersion:"))
                        return line.Substring(line.IndexOf(':') + 1).Trim();
                }
            }
            catch
            {
            }
            return null;
        }

        private static string ReadProjectVersion(string dir)
        {
            return ReadProjectVersionOrNull(dir) ?? "1.1.1";
        }

        private void BrowseFolder()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择项目位置";
                dlg.ShowNewFolderButton = true;
                string cur = (_txtPath.Text ?? "").Trim();
                dlg.SelectedPath = Directory.Exists(cur)
                    ? cur
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    _txtPath.Text = dlg.SelectedPath;
            }
        }

        private void CreateProject()
        {
            string name = (_txtName.Text ?? "").Trim();
            string location = (_txtPath.Text ?? "").Trim();

            if (name.Length == 0)
            {
                MessageBox.Show(this, "请输入项目名称。", "创建项目", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _txtName.Focus();
                return;
            }
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                MessageBox.Show(this, "项目名称包含非法字符，请重新输入。", "创建项目", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _txtName.Focus();
                return;
            }
            if (location.Length == 0)
                location = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!Path.IsPathRooted(location))
            {
                MessageBox.Show(this, "请填写完整的项目位置路径，例如：C:\\Users\\Administrator\\Projects", "创建项目", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _txtPath.Focus();
                return;
            }
            if (!Directory.Exists(location))
            {
                var rc = MessageBox.Show(this,
                    "位置目录不存在：\n" + location + "\n\n是否现在创建该目录？",
                    "创建项目", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (rc != DialogResult.Yes) { _txtPath.Focus(); return; }
                try { Directory.CreateDirectory(location); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "无法创建位置目录：\n" + ex.Message, "创建项目", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
            }

            string dir;
            try
            {
                dir = Path.GetFullPath(Path.Combine(location, name));
            }
            catch
            {
                MessageBox.Show(this, "项目位置无效。", "创建项目", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _txtPath.Focus();
                return;
            }

            if (File.Exists(dir))
            {
                MessageBox.Show(this, "该位置已存在同名文件：\n" + dir, "创建项目", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length > 0)
            {
                var r = MessageBox.Show(this,
                    "目录已存在且不为空：\n" + dir + "\n\n仍要在其中创建项目吗？",
                    "创建项目", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) return;
            }

            try
            {
                Directory.CreateDirectory(Path.Combine(dir, "Assets", "Scenes"));
                Directory.CreateDirectory(Path.Combine(dir, "Assets", "Scripts"));
                Directory.CreateDirectory(Path.Combine(dir, "Assets", "Materials"));
                Directory.CreateDirectory(Path.Combine(dir, "ProjectSettings"));
                Directory.CreateDirectory(Path.Combine(dir, "Packages"));

                WriteText(Path.Combine(dir, "ProjectSettings", "ProjectVersion.txt"),
                    "m_EditorVersion: 1.1.1\r\nm_EditorVersionWithRevision: 1.1.1 (000000000000)\r\n");
                WriteText(Path.Combine(dir, "ProjectSettings", "ProjectSettings.asset"),
                    PlayerSettingsYaml.Replace("{PROJECT}", name));
                WriteText(Path.Combine(dir, "ProjectSettings", "TagManager.asset"), TagManagerYaml);
                WriteText(Path.Combine(dir, "Packages", "manifest.json"), ManifestJson);
                WriteText(Path.Combine(dir, "Assets", "Scenes", "SampleScene.unity"),
                    Form1.SceneToJson(Form1.CreateDefaultScene("SampleScene")));
                WriteText(Path.Combine(dir, ".gitignore"), GitignoreText);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "创建项目失败：\n" + ex.Message, "创建项目", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            _projects.Insert(0, new ProjectItem
            {
                Name = name,
                Path = dir,
                Modified = "刚刚",
                Version = "1.1.1"
            });
            SaveProjects();
            _selectedRow = -1;
            OpenEditor(name, dir);
        }

        private static void WriteText(string path, string content)
        {
            File.WriteAllText(path, content, new UTF8Encoding(false));
        }

        private const string PlayerSettingsYaml =
            "%YAML 1.1\r\n" +
            "%TAG !u! tag:unity3d.com,2011:\r\n" +
            "--- !u!129 &1\r\n" +
            "PlayerSettings:\r\n" +
            "  m_ObjectHideFlags: 0\r\n" +
            "  serializedVersion: 26\r\n" +
            "  productGUID: 00000000000000000000000000000000\r\n" +
            "  companyName: DefaultCompany\r\n" +
            "  productName: {PROJECT}\r\n" +
            "  defaultScreenWidth: 1920\r\n" +
            "  defaultScreenHeight: 1080\r\n" +
            "  runInBackground: 1\r\n" +
            "  m_ActiveColorSpace: 0\r\n";

        private const string TagManagerYaml =
            "%YAML 1.1\r\n" +
            "%TAG !u! tag:unity3d.com,2011:\r\n" +
            "--- !u!78 &1\r\n" +
            "TagManager:\r\n" +
            "  serializedVersion: 2\r\n" +
            "  tags: []\r\n" +
            "  layers:\r\n" +
            "  - Default\r\n" +
            "  - TransparentFX\r\n" +
            "  - Ignore Raycast\r\n" +
            "  - \r\n" +
            "  - Water\r\n" +
            "  - UI\r\n" +
            "  - \r\n" +
            "  - \r\n" +
            "  - \r\n" +
            "  - \r\n" +
            "  - \r\n" +
            "  - \r\n" +
            "  m_SortingLayers:\r\n" +
            "  - name: Default\r\n" +
            "    uniqueID: 0\r\n" +
            "    locked: 0\r\n";

        private const string ManifestJson =
            "{\r\n" +
            "  \"dependencies\": {\r\n" +
            "    \"com.unity.ide.visualstudio\": \"2.0.22\",\r\n" +
            "    \"com.unity.test-framework\": \"1.1.33\",\r\n" +
            "    \"com.unity.ugui\": \"1.0.0\",\r\n" +
            "    \"com.unity.modules.ai\": \"1.0.0\",\r\n" +
            "    \"com.unity.modules.animation\": \"1.0.0\",\r\n" +
            "    \"com.unity.modules.audio\": \"1.0.0\",\r\n" +
            "    \"com.unity.modules.imageconversion\": \"1.0.0\",\r\n" +
            "    \"com.unity.modules.jsonserialize\": \"1.0.0\",\r\n" +
            "    \"com.unity.modules.physics\": \"1.0.0\",\r\n" +
            "    \"com.unity.modules.physics2d\": \"1.0.0\",\r\n" +
            "    \"com.unity.modules.ui\": \"1.0.0\",\r\n" +
            "    \"com.unity.modules.uielements\": \"1.0.0\"\r\n" +
            "  }\r\n" +
            "}\r\n";

        private const string GitignoreText =
            "# Tuanjie / Unity 生成目录\r\n" +
            "[Ll]ibrary/\r\n" +
            "[Tt]emp/\r\n" +
            "[Oo]bj/\r\n" +
            "[Bb]uild/\r\n" +
            "[Bb]uilds/\r\n" +
            "[Ll]ogs/\r\n" +
            "[Uu]ser[Ss]ettings/\r\n" +
            "*.csproj\r\n" +
            "*.sln\r\n" +
            "*.user\r\n";

        private void OpenEditor(string name, string path)
        {
            try
            {
                var ed = new Form1(name, path);
                ed.FormClosed += delegate
                {
                    _page = Page.Projects;
                    RecalcLayout();
                    Invalidate();
                    Show();
                    Activate();
                };
                Hide();
                ed.Show();
            }
            catch
            {
                Show();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RecalcLayout();
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84;
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1)
                {
                    int lp = m.LParam.ToInt32();
                    var sp = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                    var p = PointToClient(sp);
                    m.Result = (IntPtr)HitTestNonClient(p);
                }
                return;
            }
            base.WndProc(ref m);
        }

        private int HitTestNonClient(Point p)
        {
            if (WindowState == FormWindowState.Maximized) return 1;

            int b = Px(5);
            bool left = p.X <= b, right = p.X >= ClientSize.Width - b, top = p.Y <= b, bottom = p.Y >= ClientSize.Height - b;
            if (top && left) return 13;
            if (top && right) return 14;
            if (bottom && left) return 16;
            if (bottom && right) return 17;
            if (left) return 10;
            if (right) return 11;
            if (top) return 12;
            if (bottom) return 15;

            if (p.Y < _rTitle.Bottom && !_rMin.Contains(p) && !_rMax.Contains(p) && !_rClose.Contains(p))
                return 2; // HTCAPTION

            return 1;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _fTitle.Dispose();
                _fBody.Dispose();
                _fSmall.Dispose();
                _fTiny.Dispose();
                _fH1.Dispose();
                _fH2.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
