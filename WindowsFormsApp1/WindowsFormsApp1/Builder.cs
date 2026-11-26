using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    /// <summary>打包上下文：打开 Build Settings 时由编辑器（Form1）生成</summary>
    internal sealed class BuildContext
    {
        public string ProjectRoot;
        public string ProductName = "My Game";
        public string CompanyName = "DefaultCompany";
        public string ActiveSceneRel;
        public string ActiveSceneJson;
        public string EditorExePath;
        public List<BuildScene> Scenes = new List<BuildScene>();
    }

    /// <summary>Build Settings 里的一行场景</summary>
    internal sealed class BuildScene
    {
        public string Rel;
        public string Name;
        public bool Enabled = true;
    }

    /// <summary>
    /// 把工程打包成可直接运行的 Windows exe：
    /// 输出目录下生成 &lt;产品名&gt;.exe（编辑器 exe 副本）与 Game_Data（scene.json + Assets 资源 + game.json 清单）。
    /// 播放器启动时发现 Game_Data\game.json 就直接运行游戏，不再进入编辑器。
    /// </summary>
    internal static class GameBuilder
    {
        public static string Build(BuildContext ctx, string outputDir, bool copyPdb, Action<string> log)
        {
            if (ctx == null) throw new InvalidOperationException("缺少打包上下文。");

            List<BuildScene> scenes = new List<BuildScene>();
            if (ctx.Scenes != null)
                foreach (BuildScene s in ctx.Scenes)
                    if (s != null && s.Enabled) scenes.Add(s);
            if (scenes.Count == 0)
                throw new InvalidOperationException("No scenes have been added to the build. 请先勾选要打包的场景。");
            if (string.IsNullOrEmpty(outputDir))
                throw new InvalidOperationException("未选择打包位置。");

            string exeSource = ctx.EditorExePath;
            if (string.IsNullOrEmpty(exeSource) || !File.Exists(exeSource))
                exeSource = Application.ExecutablePath;
            if (string.IsNullOrEmpty(exeSource) || !File.Exists(exeSource))
                throw new InvalidOperationException("找不到编辑器可执行文件。");

            string fullOut = Path.GetFullPath(outputDir);
            string editorDir = Path.GetDirectoryName(Path.GetFullPath(exeSource));
            if (string.Equals(fullOut.TrimEnd('\\'), editorDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("输出目录不能是编辑器所在目录，请选择其它打包位置。");
            string product = SanitizeFileName(string.IsNullOrWhiteSpace(ctx.ProductName) ? "My Game" : ctx.ProductName);
            string exeName = product + ".exe";
            string exeTarget = Path.Combine(fullOut, exeName);
            if (string.Equals(Path.GetFullPath(exeSource), exeTarget, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("输出目录与编辑器所在目录相同，请选择其它打包位置。");

            Directory.CreateDirectory(fullOut);
            Log(log, "Build: 输出位置 " + fullOut);

            string dataDir = Path.Combine(fullOut, "Game_Data");
            if (Directory.Exists(dataDir))
            {
                try { Directory.Delete(dataDir, true); }
                catch (Exception ex) { Log(log, "Build: 无法清理旧的 Game_Data（" + ex.Message + "），将覆盖写入。"); }
            }
            Directory.CreateDirectory(dataDir);

            Log(log, "Build: 复制可执行文件 → " + exeName);
            File.Copy(exeSource, exeTarget, true);
            if (copyPdb)
            {
                string pdbSrc = Path.ChangeExtension(exeSource, ".pdb");
                if (File.Exists(pdbSrc))
                    File.Copy(pdbSrc, Path.ChangeExtension(exeTarget, ".pdb"), true);
            }
            string configSrc = exeSource + ".config";
            if (File.Exists(configSrc))
                File.Copy(configSrc, exeTarget + ".config", true);

            string assetsSrc = string.IsNullOrEmpty(ctx.ProjectRoot) ? null : Path.Combine(ctx.ProjectRoot, "Assets");
            int copied = 0;
            if (assetsSrc != null && Directory.Exists(assetsSrc))
                copied = CopyAssets(assetsSrc, Path.Combine(dataDir, "Assets"));
            Log(log, "Build: 拷贝资源文件 " + copied + " 个");

            BuildScene first = scenes[0];
            if (scenes.Count > 1)
                Log(log, "Build: 运行时只加载第一个场景 " + first.Name + "。");

            string sceneJson;
            if (!string.IsNullOrEmpty(ctx.ActiveSceneJson) &&
                string.Equals(first.Rel, ctx.ActiveSceneRel, StringComparison.OrdinalIgnoreCase))
            {
                sceneJson = ctx.ActiveSceneJson;
            }
            else
            {
                string sceneAbs = Path.Combine(ctx.ProjectRoot ?? "",
                    (first.Rel ?? "").Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(sceneAbs))
                    throw new FileNotFoundException("找不到场景文件：" + sceneAbs);
                sceneJson = File.ReadAllText(sceneAbs);
            }
            File.WriteAllText(Path.Combine(dataDir, "scene.json"), sceneJson, new UTF8Encoding(false));

            Dictionary<string, object> manifest = new Dictionary<string, object>();
            manifest["productName"] = product;
            manifest["companyName"] = string.IsNullOrEmpty(ctx.CompanyName) ? "DefaultCompany" : ctx.CompanyName;
            manifest["scene"] = "scene.json";
            manifest["width"] = 960;
            manifest["height"] = 540;
            manifest["version"] = "1.0";
            manifest["buildTime"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            List<string> sceneNames = new List<string>();
            foreach (BuildScene s in scenes) sceneNames.Add(s.Name);
            manifest["scenes"] = sceneNames;
            File.WriteAllText(Path.Combine(dataDir, "game.json"),
                new JavaScriptSerializer().Serialize(manifest), new UTF8Encoding(false));

            Log(log, "Build: 场景 " + first.Name + " 已打包");
            Log(log, "Build: 成功 → " + exeTarget);
            return exeTarget;
        }

        private static int CopyAssets(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            int n = 0;
            try
            {
                foreach (string file in Directory.GetFiles(src))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (ext == ".meta" || ext == ".unity") continue;
                    File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), true);
                    n++;
                }
                foreach (string dir in Directory.GetDirectories(src))
                {
                    string name = Path.GetFileName(dir);
                    if (name.StartsWith(".")) continue;
                    n += CopyAssets(dir, Path.Combine(dst, name));
                }
            }
            catch (Exception ex)
            {
                Log(null, "Build: 拷贝资源时出错（" + ex.Message + "），继续打包。");
            }
            return n;
        }

        private static string SanitizeFileName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(name.Length);
            foreach (char c in name)
                sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
            string result = sb.ToString().Trim();
            return string.IsNullOrEmpty(result) ? "My Game" : result;
        }

        private static void Log(Action<string> log, string text)
        {
            if (log != null) log(text);
        }
    }

    /// <summary>Build Settings 窗口（深色，对齐参考截图：Scenes In Build / Platform / Target Platform / Build 按钮）</summary>
    internal sealed class BuildSettingsForm : Form
    {
        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HTCAPTION = 0x2;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private static readonly Color Bg = Color.FromArgb(56, 56, 56);
        private static readonly Color TitleBg = Color.FromArgb(48, 48, 48);
        private static readonly Color FieldBg = Color.FromArgb(42, 42, 42);
        private static readonly Color FieldBorder = Color.FromArgb(28, 28, 28);
        private static readonly Color TextColor = Color.FromArgb(214, 214, 214);
        private static readonly Color DimText = Color.FromArgb(140, 140, 140);
        private static readonly Color Accent = Color.FromArgb(62, 110, 158);
        private static readonly Color ButtonBg = Color.FromArgb(76, 76, 76);
        private static readonly Color ButtonHover = Color.FromArgb(94, 94, 94);
        private static readonly Color ButtonBorder = Color.FromArgb(104, 104, 104);

        private readonly BuildContext _ctx;
        private readonly Action<string> _log;
        private readonly bool _autoRun;
        private readonly List<BuildScene> _scenes = new List<BuildScene>();

        private readonly Font _font = new Font("Segoe UI", 8.5f);
        private readonly Font _fontTitle = new Font("Segoe UI", 9.5f);
        private readonly Font _fontBold = new Font("Segoe UI", 8.5f, FontStyle.Bold);

        private readonly string[] _platforms =
        {
            "Windows, Mac, Linux", "Dedicated Server", "MiniGame", "Android", "iOS", "Web", "Playable Ads (Preview)"
        };

        private Rectangle _rTitle, _rClose, _rScenesLabel, _rList, _rAddOpen;
        private Rectangle _rPlatform, _rSettings, _rImportHeader, _rImport;
        private Rectangle _rPlayerSettings, _rBuild, _rBuildRun;
        private Rectangle _rComboTarget, _rComboArch, _rComboCompression, _rComboMaxSize, _rComboTexCompression;
        private Rectangle _rCheckPdb, _rCheckVs, _rCheckDev, _rCheckAuto, _rCheckDeep, _rCheckScript;
        private Rectangle[] _sceneRows = new Rectangle[0];
        private Rectangle[] _platformRows = new Rectangle[0];

        private string _targetPlatform = "Windows";
        private string _architecture = "x86_64";
        private string _compression = "Default";
        private bool _copyPdb = true;
        private bool _createVs;
        private bool _devBuild;
        private bool _autoconnect;
        private bool _deepProfiling;
        private bool _scriptDebugging = true;

        private string _hot;

        public BuildSettingsForm(BuildContext ctx, Action<string> log, bool autoRun)
        {
            _ctx = ctx ?? new BuildContext();
            _log = log;
            _autoRun = autoRun;
            if (_ctx.Scenes != null)
                foreach (BuildScene s in _ctx.Scenes)
                    if (s != null) _scenes.Add(new BuildScene { Rel = s.Rel, Name = s.Name, Enabled = s.Enabled });

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Build Settings";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            ClientSize = new Size(Px(680), Px(560));
            RecalcLayout();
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

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_autoRun) BeginInvoke(new Action(() => DoBuild(true)));
        }

        private void RecalcLayout()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            int pad = Px(10);
            int titleH = Px(28);
            _rTitle = new Rectangle(0, 0, w, titleH);
            _rClose = new Rectangle(w - Px(32), 0, Px(32), titleH);

            int y = titleH + Px(10);
            _rScenesLabel = new Rectangle(pad, y, w - pad * 2, Px(15));
            y += Px(18);
            _rList = new Rectangle(pad, y, w - pad * 2, Px(150));
            _rAddOpen = new Rectangle(_rList.Right - Px(118), _rList.Bottom - Px(26), Px(110), Px(20));

            y = _rList.Bottom + Px(10);
            _rPlatform = new Rectangle(pad, y, Px(185), Px(226));
            int sx = _rPlatform.Right + Px(6);
            _rSettings = new Rectangle(sx, y, w - sx - pad, Px(226));

            y = _rPlatform.Bottom + Px(12);
            _rImportHeader = new Rectangle(pad, y, w - pad * 2, Px(15));
            y += Px(19);
            _rImport = new Rectangle(pad, y, w - pad * 2, Px(46));

            int by = h - Px(34);
            _rPlayerSettings = new Rectangle(pad, by, Px(112), Px(24));
            _rBuildRun = new Rectangle(w - pad - Px(100), by, Px(100), Px(24));
            _rBuild = new Rectangle(_rBuildRun.Left - Px(6) - Px(82), by, Px(82), Px(24));

            _sceneRows = new Rectangle[_scenes.Count];
            int ry = _rList.Top + Px(6);
            for (int i = 0; i < _scenes.Count; i++)
            {
                _sceneRows[i] = new Rectangle(_rList.Left + Px(3), ry, _rList.Width - Px(6), Px(20));
                ry += Px(20);
            }

            int prY = _rPlatform.Top + Px(5);
            _platformRows = new Rectangle[_platforms.Length];
            for (int i = 0; i < _platforms.Length; i++)
            {
                _platformRows[i] = new Rectangle(_rPlatform.Left + Px(2), prY, _rPlatform.Width - Px(4), Px(24));
                prY += Px(24);
            }

            int rowY = _rSettings.Top + Px(30);
            int ctrlX = _rSettings.Left + Px(190);
            int ctrlW = Px(160);
            _rComboTarget = new Rectangle(ctrlX, rowY, ctrlW, Px(19));
            rowY += Px(22);
            _rComboArch = new Rectangle(ctrlX, rowY, ctrlW, Px(19));
            rowY += Px(22);
            _rCheckPdb = new Rectangle(ctrlX, rowY + Px(2), Px(13), Px(13));
            rowY += Px(22);
            _rCheckVs = new Rectangle(ctrlX, rowY + Px(2), Px(13), Px(13));
            rowY += Px(22);
            _rCheckDev = new Rectangle(ctrlX, rowY + Px(2), Px(13), Px(13));
            rowY += Px(22);
            _rCheckAuto = new Rectangle(ctrlX, rowY + Px(2), Px(13), Px(13));
            rowY += Px(22);
            _rCheckDeep = new Rectangle(ctrlX, rowY + Px(2), Px(13), Px(13));
            rowY += Px(22);
            _rCheckScript = new Rectangle(ctrlX, rowY + Px(2), Px(13), Px(13));
            rowY += Px(22);
            _rComboCompression = new Rectangle(ctrlX, rowY, ctrlW, Px(19));

            int iy = _rImport.Top + Px(2);
            _rComboMaxSize = new Rectangle(ctrlX, iy, ctrlW, Px(19));
            _rComboTexCompression = new Rectangle(ctrlX, iy + Px(22), ctrlW, Px(19));
        }

        // ==================== 绘制 ====================

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Bg);

            // 标题栏
            using (var b = new SolidBrush(TitleBg))
                g.FillRectangle(b, _rTitle);
            using (var p = new Pen(Color.FromArgb(38, 38, 38)))
                g.DrawLine(p, 0, _rTitle.Bottom - 1, _rTitle.Right, _rTitle.Bottom - 1);
            TextRenderer.DrawText(g, "Build Settings", _fontTitle,
                new Rectangle(Px(10), _rTitle.Top, _rTitle.Width - Px(60), _rTitle.Height),
                Color.FromArgb(226, 226, 226),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
            Color closeColor = _hot == "close" ? Color.White : Color.FromArgb(200, 200, 200);
            if (_hot == "close")
            {
                using (var b = new SolidBrush(Color.FromArgb(196, 43, 28)))
                    g.FillRectangle(b, _rClose);
            }
            using (var p = new Pen(closeColor, 1.4f))
            {
                int cx = _rClose.Left + _rClose.Width / 2;
                int cy = _rClose.Top + _rClose.Height / 2;
                g.DrawLine(p, cx - 5, cy - 5, cx + 5, cy + 5);
                g.DrawLine(p, cx + 5, cy - 5, cx - 5, cy + 5);
            }

            // Scenes In Build
            TextRenderer.DrawText(g, "Scenes In Build", _fontBold, _rScenesLabel, Color.FromArgb(228, 228, 228),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            DrawField(g, _rList);

            for (int i = 0; i < _sceneRows.Length; i++)
            {
                Rectangle r = _sceneRows[i];
                if (_hot == "scene:" + i)
                {
                    using (var b = new SolidBrush(Color.FromArgb(50, 50, 50)))
                        g.FillRectangle(b, r);
                }
                DrawCheck(g, new Rectangle(r.Left + Px(6), r.Top + Px(4), Px(12), Px(12)), _scenes[i].Enabled, false);
                Icons.Draw(g, IconKind.SceneFile, new RectangleF(r.Left + Px(26), r.Top + Px(3), Px(13), Px(13)),
                    Color.FromArgb(180, 195, 208));
                TextRenderer.DrawText(g, string.IsNullOrEmpty(_scenes[i].Name) ? "SampleScene" : _scenes[i].Name,
                    _font, new Rectangle(r.Left + Px(44), r.Top, r.Width - Px(50), r.Height),
                    TextColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }
            DrawButton(g, _rAddOpen, "Add Open Scenes", _hot == "addopen");

            // Platform 列表
            DrawField(g, _rPlatform);
            for (int i = 0; i < _platformRows.Length; i++)
            {
                Rectangle r = _platformRows[i];
                bool selected = i == 0; // 当前仅支持 Windows
                if (selected)
                {
                    using (var b = new SolidBrush(Accent))
                        g.FillRectangle(b, r);
                }
                else if (_hot == "platform:" + i)
                {
                    using (var b = new SolidBrush(Color.FromArgb(52, 52, 52)))
                        g.FillRectangle(b, r);
                }
                DrawPlatformIcon(g, new Rectangle(r.Left + Px(8), r.Top + Px(7), Px(12), Px(11)),
                    selected ? Color.White : Color.FromArgb(170, 190, 210));
                TextRenderer.DrawText(g, _platforms[i], _font,
                    new Rectangle(r.Left + Px(26), r.Top, r.Width - Px(30), r.Height),
                    selected ? Color.White : TextColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }

            // Windows 平台设置
            DrawCheck(g, new Rectangle(_rSettings.Left + Px(6), _rSettings.Top + Px(7), Px(12), Px(12)), true, false);
            TextRenderer.DrawText(g, "Windows, Mac, Linux", _font,
                new Rectangle(_rSettings.Left + Px(24), _rSettings.Top + Px(4), _rSettings.Width - Px(30), Px(18)),
                TextColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            DrawSettingRow(g, "Target Platform", _rComboTarget, _targetPlatform);
            DrawSettingRow(g, "Architecture", _rComboArch, _architecture);
            DrawCheckRow(g, "Copy PDB Files", _rCheckPdb, _copyPdb, true);
            DrawCheckRow(g, "Create Visual Studio Solution", _rCheckVs, _createVs, true);
            DrawCheckRow(g, "Development Build", _rCheckDev, _devBuild, true);
            DrawCheckRow(g, "Autoconnect Profiler", _rCheckAuto, _autoconnect, _devBuild);
            DrawCheckRow(g, "Deep Profiling Support", _rCheckDeep, _deepProfiling, _devBuild);
            DrawCheckRow(g, "Script Debugging", _rCheckScript, _scriptDebugging, _devBuild);
            DrawSettingRow(g, "Compression Method", _rComboCompression, _compression);

            // Asset Import Overrides
            TextRenderer.DrawText(g, "\u25B8  Asset Import Overrides", _font,
                _rImportHeader, Color.FromArgb(200, 200, 200),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            DrawSettingRow(g, "Max Texture Size", _rComboMaxSize, "No Override");
            DrawSettingRow(g, "Texture Compression", _rComboTexCompression, "No Override");

            // 底部按钮
            DrawButton(g, _rPlayerSettings, "Player Settings...", _hot == "player");
            DrawButton(g, _rBuild, "Build", _hot == "build");
            DrawButton(g, _rBuildRun, "Build And Run", _hot == "buildrun");
        }

        private void DrawSettingRow(Graphics g, string label, Rectangle ctrl, string value)
        {
            int rowTop = ctrl.Top - Px(2);
            TextRenderer.DrawText(g, label, _font,
                new Rectangle(_rSettings.Left + Px(8), rowTop, Px(178), ctrl.Height + Px(4)),
                TextColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            DrawCombo(g, ctrl, value);
        }

        private void DrawCheckRow(Graphics g, string label, Rectangle box, bool on, bool enabled)
        {
            Color color = enabled ? TextColor : DimText;
            TextRenderer.DrawText(g, label, _font,
                new Rectangle(_rSettings.Left + Px(8), box.Top - Px(3), Px(178), box.Height + Px(6)),
                color, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            DrawCheck(g, box, on, !enabled);
        }

        private void DrawCheck(Graphics g, Rectangle r, bool on, bool dim)
        {
            Color fill = on ? Color.FromArgb(44, 111, 184) : Color.FromArgb(40, 40, 40);
            Color border = dim ? Color.FromArgb(70, 70, 70) : Color.FromArgb(on ? 96 : 90, on ? 150 : 90, on ? 206 : 90);
            using (var path = Theme.RoundRect(r, 2f))
            using (var b = new SolidBrush(fill))
            using (var p = new Pen(border))
            {
                g.FillPath(b, path);
                g.DrawPath(p, path);
            }
            if (on)
            {
                using (var p = new Pen(dim ? Color.FromArgb(150, 150, 150) : Color.White, 1.6f))
                {
                    g.DrawLine(p, r.Left + r.Width * 0.24f, r.Top + r.Height * 0.52f,
                        r.Left + r.Width * 0.44f, r.Top + r.Height * 0.72f);
                    g.DrawLine(p, r.Left + r.Width * 0.44f, r.Top + r.Height * 0.72f,
                        r.Left + r.Width * 0.78f, r.Top + r.Height * 0.3f);
                }
            }
        }

        private void DrawCombo(Graphics g, Rectangle r, string value)
        {
            DrawField(g, r);
            TextRenderer.DrawText(g, value, _font,
                new Rectangle(r.Left + Px(7), r.Top, r.Width - Px(24), r.Height),
                TextColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            using (var p = new Pen(Color.FromArgb(170, 170, 170), 1.2f))
            {
                float cx = r.Right - Px(12);
                float cy = r.Top + r.Height / 2f;
                g.DrawLines(p, new[]
                {
                    new PointF(cx - 4f, cy - 2f),
                    new PointF(cx, cy + 2f),
                    new PointF(cx + 4f, cy - 2f)
                });
            }
        }

        private void DrawField(Graphics g, Rectangle r)
        {
            using (var b = new SolidBrush(FieldBg))
                g.FillRectangle(b, r);
            using (var p = new Pen(FieldBorder))
                g.DrawRectangle(p, r.Left, r.Top, r.Width - 1, r.Height - 1);
        }

        private void DrawButton(Graphics g, Rectangle r, string text, bool hover)
        {
            Theme.FillRound(g, r, Px(2), hover ? ButtonHover : ButtonBg);
            Theme.DrawRound(g, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Px(2), ButtonBorder);
            TextRenderer.DrawText(g, text, _font, r, Color.FromArgb(232, 232, 232),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private static void DrawPlatformIcon(Graphics g, Rectangle r, Color color)
        {
            using (var p = new Pen(color, 1.1f))
            using (var b = new SolidBrush(Color.FromArgb(120, color)))
            {
                Rectangle screen = new Rectangle(r.Left, r.Top, r.Width, Math.Max(5, r.Height - 3));
                g.FillRectangle(b, screen);
                g.DrawRectangle(p, screen);
                int standX = screen.Left + screen.Width / 2;
                g.DrawLine(p, standX, screen.Bottom, standX, r.Bottom);
                g.DrawLine(p, standX - 3, r.Bottom, standX + 3, r.Bottom);
            }
        }

        // ==================== 交互 ====================

        private string HitTest(Point p)
        {
            if (_rClose.Contains(p)) return "close";
            if (_rBuild.Contains(p)) return "build";
            if (_rBuildRun.Contains(p)) return "buildrun";
            if (_rPlayerSettings.Contains(p)) return "player";
            if (_rAddOpen.Contains(p)) return "addopen";
            for (int i = 0; i < _sceneRows.Length; i++)
                if (_sceneRows[i].Contains(p)) return "scene:" + i;
            for (int i = 1; i < _platformRows.Length; i++)
                if (_platformRows[i].Contains(p)) return "platform:" + i;
            if (_rComboTarget.Contains(p)) return "combo:target";
            if (_rComboArch.Contains(p)) return "combo:arch";
            if (_rComboCompression.Contains(p)) return "combo:compression";
            if (_rComboMaxSize.Contains(p)) return "combo:maxsize";
            if (_rComboTexCompression.Contains(p)) return "combo:texcompression";
            if (_rCheckPdb.Contains(p)) return "check:pdb";
            if (_rCheckVs.Contains(p)) return "check:vs";
            if (_rCheckDev.Contains(p)) return "check:dev";
            if (_devBuild && _rCheckAuto.Contains(p)) return "check:auto";
            if (_devBuild && _rCheckDeep.Contains(p)) return "check:deep";
            if (_devBuild && _rCheckScript.Contains(p)) return "check:script";
            if (IsInSettingLabel(p, _rComboTarget)) return "combo:target";
            if (IsInSettingLabel(p, _rComboArch)) return "combo:arch";
            if (IsInSettingLabel(p, _rComboCompression)) return "combo:compression";
            if (_rTitle.Contains(p)) return "title";
            return null;
        }

        private bool IsInSettingLabel(Point p, Rectangle ctrl)
        {
            Rectangle label = new Rectangle(_rSettings.Left, ctrl.Top - Px(2), Px(180), ctrl.Height + Px(4));
            return label.Contains(p);
        }

        private static bool IsClickable(string id)
        {
            return id != null && id != "title";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string hit = HitTest(e.Location);
            if (hit != _hot)
            {
                _hot = hit;
                Cursor = IsClickable(hit) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hot != null)
            {
                _hot = null;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            string hit = HitTest(e.Location);

            if (hit == "title")
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
                return;
            }
            if (hit == "close") { Close(); return; }
            if (hit == "addopen") { AddOpenScenes(); return; }
            if (hit == "player")
            {
                MessageBox.Show(this,
                    "Player Settings 暂未提供。\n打包时产品名默认使用工程名「" + _ctx.ProductName + "」。",
                    "Player Settings", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (hit == "build") { DoBuild(false); return; }
            if (hit == "buildrun") { DoBuild(true); return; }

            if (hit != null && hit.StartsWith("scene:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(hit.Substring(6), out idx) && idx >= 0 && idx < _scenes.Count)
                {
                    _scenes[idx].Enabled = !_scenes[idx].Enabled;
                    Invalidate();
                }
                return;
            }
            if (hit != null && hit.StartsWith("platform:", StringComparison.Ordinal))
            {
                MessageBox.Show(this, "当前版本仅支持 Windows 打包。\n（Windows, Mac, Linux 目标实际输出 Windows exe）",
                    "Platform", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (hit == "combo:target")
                ShowComboMenu(_rComboTarget, new[] { "Windows" }, _targetPlatform, delegate(string v) { _targetPlatform = v; });
            else if (hit == "combo:arch")
                ShowComboMenu(_rComboArch, new[] { "x86_64", "x86" }, _architecture, delegate(string v) { _architecture = v; });
            else if (hit == "combo:compression")
                ShowComboMenu(_rComboCompression, new[] { "Default", "LZ4", "LZ4HC" }, _compression, delegate(string v) { _compression = v; });
            else if (hit == "combo:maxsize")
                ShowComboMenu(_rComboMaxSize, new[] { "No Override" }, "No Override", null);
            else if (hit == "combo:texcompression")
                ShowComboMenu(_rComboTexCompression, new[] { "No Override" }, "No Override", null);
            else if (hit == "check:pdb") { _copyPdb = !_copyPdb; Invalidate(); }
            else if (hit == "check:vs") { _createVs = !_createVs; Invalidate(); }
            else if (hit == "check:dev") { _devBuild = !_devBuild; Invalidate(); }
            else if (hit == "check:auto") { _autoconnect = !_autoconnect; Invalidate(); }
            else if (hit == "check:deep") { _deepProfiling = !_deepProfiling; Invalidate(); }
            else if (hit == "check:script") { _scriptDebugging = !_scriptDebugging; Invalidate(); }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                Close();
                e.Handled = true;
            }
        }

        private void AddOpenScenes()
        {
            string rel = _ctx.ActiveSceneRel;
            if (string.IsNullOrEmpty(rel))
            {
                MessageBox.Show(this, "没有打开的场景。", "Add Open Scenes", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            foreach (BuildScene s in _scenes)
            {
                if (string.Equals(s.Rel, rel, StringComparison.OrdinalIgnoreCase))
                {
                    s.Enabled = true;
                    Invalidate();
                    return;
                }
            }
            string name = Path.GetFileNameWithoutExtension(rel);
            _scenes.Insert(0, new BuildScene { Rel = rel, Name = name, Enabled = true });
            RecalcLayout();
            Invalidate();
        }

        private void ShowComboMenu(Rectangle anchor, string[] items, string current, Action<string> pick)
        {
            var menu = new ContextMenuStrip
            {
                Font = _font,
                BackColor = FieldBg,
                ForeColor = TextColor,
                ShowImageMargin = false,
                ShowCheckMargin = false,
                DropShadowEnabled = true,
                Padding = new Padding(0, Px(4), 0, Px(4)),
                Renderer = new DarkMenuRenderer()
            };
            foreach (string item in items)
            {
                string value = item;
                var mi = new ToolStripMenuItem((string.Equals(item, current) ? "\u2713 " : "    ") + item);
                mi.Padding = new Padding(Px(6), Px(4), Px(18), Px(4));
                mi.ForeColor = TextColor;
                mi.Click += delegate
                {
                    if (pick != null) pick(value);
                    Invalidate();
                };
                menu.Items.Add(mi);
            }
            menu.Closed += delegate { Invalidate(); };
            menu.Show(this, new Point(anchor.Left, anchor.Bottom));
        }

        private void DoBuild(bool andRun)
        {
            List<BuildScene> enabled = new List<BuildScene>();
            foreach (BuildScene s in _scenes) if (s.Enabled) enabled.Add(s);
            if (enabled.Count == 0)
            {
                MessageBox.Show(this, "No scenes have been added to the build.\n\n请先在 Scenes In Build 中勾选要打包的场景。",
                    "Build Settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string start = null;
            if (!string.IsNullOrEmpty(_ctx.ProjectRoot))
            {
                string buildDir = Path.Combine(_ctx.ProjectRoot, "Build");
                start = Directory.Exists(buildDir) ? buildDir : _ctx.ProjectRoot;
            }
            else
            {
                start = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            }

            string outputDir;
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择 Windows 游戏打包位置（将生成 exe 与 Game_Data）";
                dlg.ShowNewFolderButton = true;
                if (!string.IsNullOrEmpty(start) && Directory.Exists(start)) dlg.SelectedPath = start;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                outputDir = dlg.SelectedPath;
            }

            Cursor = Cursors.WaitCursor;
            try
            {
                BuildContext ctx = new BuildContext
                {
                    ProjectRoot = _ctx.ProjectRoot,
                    ProductName = _ctx.ProductName,
                    CompanyName = _ctx.CompanyName,
                    ActiveSceneRel = _ctx.ActiveSceneRel,
                    ActiveSceneJson = _ctx.ActiveSceneJson,
                    EditorExePath = _ctx.EditorExePath,
                    Scenes = enabled
                };
                string exe = GameBuilder.Build(ctx, outputDir, _copyPdb, _log);
                LogLine("Build: 完成 " + exe);

                if (andRun)
                {
                    try
                    {
                        Process.Start(exe);
                        LogLine("Build And Run: 已启动 " + Path.GetFileName(exe));
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "构建成功，但启动游戏失败：\n" + ex.Message,
                            "Build And Run", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
                else
                {
                    try { Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(exe) + "\""); }
                    catch { }
                }

                MessageBox.Show(this, "构建成功！\n\n" + exe, "Build Succeeded",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                LogLine("Build: 失败 " + ex.Message);
                MessageBox.Show(this, "构建失败：\n" + ex.Message, "Build Failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void LogLine(string text)
        {
            if (_log == null) return;
            try { _log(text); }
            catch { }
        }
    }

    /// <summary>深色下拉菜单渲染（Build Settings 的 Target Platform 等下拉）</summary>
    internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkMenuColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(Color.FromArgb(42, 42, 42)))
                e.Graphics.FillRectangle(b, new Rectangle(Point.Empty, e.ToolStrip.Size));
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected && e.Item.Enabled)
            {
                var r = new Rectangle(2, 0, e.Item.Width - 4, e.Item.Height);
                using (var b = new SolidBrush(Color.FromArgb(62, 110, 158)))
                    e.Graphics.FillRectangle(b, r);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (!e.Item.Enabled) e.TextColor = Color.FromArgb(120, 120, 120);
            else if (e.Item.Selected) e.TextColor = Color.White;
            else e.TextColor = Color.FromArgb(214, 214, 214);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using (var p = new Pen(Color.FromArgb(24, 24, 24)))
                e.Graphics.DrawRectangle(p, r);
        }
    }

    internal sealed class DarkMenuColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Color.FromArgb(42, 42, 42); } }
        public override Color MenuItemSelected { get { return Color.FromArgb(62, 110, 158); } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color MenuBorder { get { return Color.FromArgb(24, 24, 24); } }
        public override Color ImageMarginGradientBegin { get { return Color.FromArgb(42, 42, 42); } }
        public override Color ImageMarginGradientMiddle { get { return Color.FromArgb(42, 42, 42); } }
        public override Color ImageMarginGradientEnd { get { return Color.FromArgb(42, 42, 42); } }
        public override Color SeparatorDark { get { return Color.FromArgb(70, 70, 70); } }
        public override Color SeparatorLight { get { return Color.FromArgb(42, 42, 42); } }
        public override Color MenuItemSelectedGradientBegin { get { return Color.FromArgb(62, 110, 158); } }
        public override Color MenuItemSelectedGradientEnd { get { return Color.FromArgb(62, 110, 158); } }
        public override Color MenuItemPressedGradientBegin { get { return Color.FromArgb(62, 110, 158); } }
        public override Color MenuItemPressedGradientEnd { get { return Color.FromArgb(62, 110, 158); } }
    }
}
