using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    /// <summary>
    /// Preferences 窗口（深色，左侧分类列表 + 右侧设置页，对齐参考截图）。
    /// 已实现 General 页与 2D 组下各页。
    /// </summary>
    internal sealed class PreferencesForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HTCAPTION = 0x2;

        private static readonly Color Bg = Color.FromArgb(56, 56, 56);
        private static readonly Color HeaderBg = Color.FromArgb(60, 60, 60);
        private static readonly Color TitleBg = Color.FromArgb(48, 48, 48);
        private static readonly Color SideBg = Color.FromArgb(52, 52, 52);
        private static readonly Color TextColor = Color.FromArgb(214, 214, 214);
        private static readonly Color DimText = Color.FromArgb(150, 150, 150);
        private static readonly Color FieldBg = Color.FromArgb(33, 33, 33);
        private static readonly Color FieldBorder = Color.FromArgb(65, 65, 65);
        private static readonly Color FieldText = Color.FromArgb(205, 205, 205);
        private static readonly Color Accent = Color.FromArgb(62, 110, 158);
        private static readonly Color HoverBorder = Color.FromArgb(76, 138, 200);
        private static readonly Color PopupBg = Color.FromArgb(222, 222, 222);
        private static readonly Color PopupBorder = Color.FromArgb(92, 92, 92);
        private static readonly Color PopupHoverBg = Color.FromArgb(243, 243, 243);
        private static readonly Color PopupText = Color.FromArgb(48, 48, 48);
        private static readonly Color PopupCheck = Color.FromArgb(46, 116, 196);
        private static readonly Color GroupText = Color.FromArgb(158, 158, 158);
        private static readonly Color BtnBg = Color.FromArgb(72, 72, 72);
        private static readonly Color BtnBgHot = Color.FromArgb(92, 92, 92);
        private static readonly Color BtnBorder = Color.FromArgb(100, 100, 100);
        private static readonly Color ListBg = Color.FromArgb(65, 65, 65);
        private static readonly Color LinkBlue = Color.FromArgb(86, 156, 214);
        private static readonly Color NoteBarBg = Color.FromArgb(64, 64, 64);

        private static readonly string[] LeftTools =
        {
            "SelectTool", "MoveTool", "PaintTool", "BoxTool",
            "PickingTool", "EraseTool", "FillTool"
        };
        private static readonly string[] RightTools =
        {
            "FlipXTool", "RotateClockwiseTool", "RotateCounterClockwiseTool", "FlipYTool"
        };

        private readonly Font _font = new Font("Segoe UI", 8.5f);
        private readonly Font _fontBold = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        private readonly Font _fontSmall = new Font("Segoe UI", 6.8f);
        private readonly Font _fontTitle = new Font("Segoe UI", 9.5f);
        private readonly Font _fontPage = new Font("Segoe UI", 11f, FontStyle.Bold);

        private Rectangle _rTitle, _rClose, _rSide, _rPage;
        private Rectangle[] _catRects = new Rectangle[0];
        private string _selected = "General";
        private string _hot;

        private sealed class CatItem
        {
            public string Name;
            public bool IsGroup;
            public bool Open;
            public int Indent;
        }

        private readonly List<CatItem> _cats = new List<CatItem>();
        private bool _open2D = true;
        private bool _openAnalysis = true;

        private readonly List<Row> _rows = new List<Row>();
        private readonly Dictionary<string, string> _texts = new Dictionary<string, string>();
        private readonly Dictionary<string, bool> _checks = new Dictionary<string, bool>();
        private Row _openDrop;
        private Rectangle _popupRect;
        private int _popupHover = -1;
        private Row _editRow;
        private string _editText = "";
        private bool _editFresh;
        private Row _dragSlider;
        private int _scroll;

        private sealed class Row
        {
            public string Kind;     // header / grouphead / space / check / drop / text /
                                    // color / slider / axis3 / button / widebutton / threebuttons / tools
            public string Key;
            public string Label;
            public string Value;
            public string[] Options;
            public string[] Axis;
            public int Indent;
            public Rectangle Rect;
            public Rectangle Field;
            public Rectangle Track;
            public Color SWColor;
            public float Ratio;
            public float Max;
            public bool Triangle;
            public bool Plain;
            public bool Icon;
        }

        public PreferencesForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Preferences";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            ClientSize = new Size(Px(920), Px(600));
            BuildRows();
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

        // ==================== 侧栏分类 ====================

        private void BuildCategoryItems()
        {
            _cats.Clear();
            _cats.Add(new CatItem { Name = "General" });

            _cats.Add(new CatItem { Name = "2D", IsGroup = true, Open = _open2D });
            if (_open2D)
            {
                _cats.Add(new CatItem { Name = "Animation", Indent = 1 });
                _cats.Add(new CatItem { Name = "Aserpite Importer", Indent = 1 });
                _cats.Add(new CatItem { Name = "Grid Brush", Indent = 1 });
                _cats.Add(new CatItem { Name = "Physics", Indent = 1 });
                _cats.Add(new CatItem { Name = "Sprite Editor Window", Indent = 1 });
                _cats.Add(new CatItem { Name = "SpriteShape", Indent = 1 });
                _cats.Add(new CatItem { Name = "Tile Palette", Indent = 1 });
            }

            _cats.Add(new CatItem { Name = "Analysis", IsGroup = true, Open = _openAnalysis });
            if (_openAnalysis)
                _cats.Add(new CatItem { Name = "Profiler", Indent = 1 });

            foreach (string n in new[]
            {
                "Asset Pipeline", "Colors", "Diagnostics", "External Tools", "GI Cache",
                "Jobs", "Languages", "Package Manager", "Scene View", "Scene Template",
                "Search", "Indexing", "Timeline", "UI Scaling", "Visual Scripting"
            })
                _cats.Add(new CatItem { Name = n });
        }

        private void RecalcLayout()
        {
            BuildCategoryItems();

            int w = ClientSize.Width, h = ClientSize.Height;
            _rTitle = new Rectangle(0, 0, w, Px(28));
            _rClose = new Rectangle(w - Px(32), 0, Px(32), Px(28));
            _rSide = new Rectangle(0, _rTitle.Bottom, Px(210), h - _rTitle.Bottom);
            _rPage = new Rectangle(_rSide.Right, _rTitle.Bottom, w - _rSide.Right, h - _rTitle.Bottom);

            _catRects = new Rectangle[_cats.Count];
            int y = _rSide.Top + Px(8);
            for (int i = 0; i < _cats.Count; i++)
            {
                _catRects[i] = new Rectangle(_rSide.Left, y, _rSide.Width, Px(20));
                y += Px(20);
            }

            int maxScroll = Math.Max(0, ContentHeight - ViewHeight);
            if (_scroll > maxScroll) _scroll = maxScroll;
        }

        private int RowsTop { get { return _rPage.Top + Px(46); } }

        private int LabelX { get { return _rPage.Left + Px(18); } }

        private int PageLabelWidth
        {
            get
            {
                switch (_selected)
                {
                    case "General":
                    case "Sprite Editor Window":
                        return Px(267);
                    case "Tile Palette":
                        return Px(224);
                    case "Profiler":
                        return Px(317);
                    case "Asset Pipeline":
                        return Px(217);
                    case "Colors":
                        return Px(290);
                    case "External Tools":
                        return Px(235);
                    case "Scene View":
                        return Px(300);
                    case "Search":
                        return Px(330);
                    case "Visual Scripting":
                        return Px(280);
                    case "Animation":
                    case "Aserpite Importer":
                    case "Grid Brush":
                    case "Physics":
                    case "SpriteShape":
                        return Px(157);
                    default:
                        return Px(196);
                }
            }
        }

        private int ControlX { get { return _rPage.Left + PageLabelWidth; } }

        // ==================== 页面构建 ====================

        private void BuildRows()
        {
            _rows.Clear();
            switch (_selected)
            {
                case "General": BuildGeneral(); break;
                case "Animation": BuildAnimation(); break;
                case "Aserpite Importer": BuildAserpite(); break;
                case "Grid Brush": BuildGridBrush(); break;
                case "Physics": BuildPhysics(); break;
                case "Sprite Editor Window": BuildSpriteEditor(); break;
                case "SpriteShape": BuildSpriteShape(); break;
                case "Tile Palette": BuildTilePalette(); break;
                case "Profiler": BuildProfiler(); break;
                case "Asset Pipeline": BuildAssetPipeline(); break;
                case "Colors": BuildColors(); break;
                case "Diagnostics": BuildDiagnostics(); break;
                case "External Tools": BuildExternalTools(); break;
                case "GI Cache": BuildGICache(); break;
                case "Jobs": BuildJobs(); break;
                case "Languages": BuildLanguages(); break;
                case "Package Manager": BuildPackageManager(); break;
                case "Scene View": BuildSceneView(); break;
                case "Scene Template": BuildSceneTemplate(); break;
                case "Search": BuildSearch(); break;
                case "Indexing": BuildIndexing(); break;
                case "Timeline": BuildTimeline(); break;
                case "UI Scaling": BuildUIScaling(); break;
                case "Visual Scripting": BuildVisualScripting(); break;
            }
        }

        private void BuildGeneral()
        {
            AddCheck("Load Previous Project on Startup", false);
            AddCheck("Disable Editor Analytics", false);
            AddCheck("Auto-save scenes before building", false);
            AddDrop("Script Changes While Playing", "Recompile And Continue Playing",
                new[] { "Recompile And Continue Playing", "Recompile After Finished Playing", "Stop Playing And Recompile" });
            AddDrop("Code Optimization On Startup", "Release", new[] { "Debug", "Release" });
            AddDrop("Editor Theme", "Dark", new[] { "Light", "Dark" });
            AddDrop("Editor Font", "Inter (Default)", new[] { "Inter (Default)", "System Font" });
            AddText("Busy Progress Delay", "3");
            AddCheck("Graph Snapping", true);
            AddCheck("Create Game View On Play", true);
            AddCheck("Use Project Path in Window Title", false);
            AddDrop("Interaction Mode", "Default",
                new[] { "Default", "No Throttling", "Monitor Refresh Rate (16 ms)", "Custom" });
            AddDrop("Package Manager Log Level", "Info",
                new[] { "Error", "Warn", "Info", "Verbose", "Debug", "Silly" });
            AddCheck("Enable extended Dynamic Hints", true);
            AddCheck("Perform Bump Map Check", true);
            AddCheck("Timestamp Editor log entries", false);
            AddCheck("Enable PlayMode Tooltips", false);
            _rows.Add(new Row { Kind = "header", Label = "Hierarchy window" });
            AddCheck("Enable Alphanumeric Sorting", false, Px(14));
            AddDrop("Default Prefab Mode", "In Context", new[] { "In Isolation", "In Context" }, Px(14));
        }

        private void BuildAnimation()
        {
            AddCheck("Hide Tool Text", false);
            AddColor("Selected Outline Color", Color.FromArgb(255, 127, 0));
            AddSlider("Sprite Outline Size", "1", 13f);
            AddSlider("Bone Outline Size", "1", 3.2f);
        }

        private void BuildAserpite()
        {
            AddCheck("Background Import", false);
        }

        private void BuildGridBrush()
        {
            AddCheck("Show Flood Fill Preview", true);
        }

        private void BuildPhysics()
        {
            AddGroupHead("Colliders", false);
            AddColor("Awake Color (Outline)", Color.FromArgb(145, 244, 139));
            AddColor("Awake Color (Filled)", Color.FromArgb(145, 244, 139));
            AddColor("Asleep Color (Outline)", Color.FromArgb(65, 128, 62));
            AddColor("Asleep Color (Filled)", Color.FromArgb(65, 128, 62));
            AddColor("Bounds Color", Color.FromArgb(255, 255, 0));
            AddGroupHead("Contacts", false);
            AddColor("Contact Color", Color.FromArgb(255, 0, 255));
            AddSlider("Contact Arrow Scale", "0.2", 2.5f);
            AddSpacer();
            AddWideButton("Set Defaults");
        }

        private void BuildSpriteEditor()
        {
            AddCheck("Show Apply Confirmation", false);
            AddCheck("Show Revert Confirmation", false);
        }

        private void BuildSpriteShape()
        {
            AddGroupHead("Control Points", true);
            AddColor("ControlPoint Color", Color.White);
            AddColor("ControlPoint (Selected)", Color.FromArgb(255, 235, 4));
            AddGroupHead("Splines and Tangent", true);
            AddColor("Spline Color", Color.White);
            AddColor("Spline Color (Hovered)", Color.FromArgb(255, 235, 4));
            AddColor("Tangent Color", Color.FromArgb(255, 235, 4));
            AddButton("Use Defaults");
        }

        private void BuildTilePalette()
        {
            AddDrop("Target Edit Mode", "Enable Dialog",
                new[] { "Enable Dialog", "Edit In Prefab Mode", "Edit In Scene" });
            AddDrop("Active Targets Sorting Mode", "None",
                new[] { "None", "Alphabetical", "ReverseAlphabetical" });
            AddCheck("Restore Edit Mode Active Target", true);
            AddDrop("Create Tile Method", "DefaultTile", new[] { "DefaultTile" });
            AddSpacer();
            AddCheck("Show Open Tile Palette in Scene View", true);
            AddSpacer();
            AddAxis3("Prefab Mode Grid Cell Size", "1", "1", "0");
            AddAxis3("Prefab Mode Grid Cell Gap", "0", "0", "0");
            AddDrop("Prefab Mode Grid Cell Layout", "Rectangle",
                new[] { "Rectangle", "Isometric", "Isometric Z As Y" });
            AddDrop("Prefab Mode Grid Cell Swizzle", "XYZ",
                new[] { "XYZ", "XZY", "YXZ", "ZYX", "ZXY" });
            AddSpacer();
            AddGroupHead("Default Tile Palette Tools", false);
            _rows.Add(new Row { Kind = "tools" });
            AddSpacer();
            _rows.Add(new Row { Kind = "threebuttons", Axis = new[] { "Save", "Revert", "Reset" } });
        }

        private void BuildProfiler()
        {
            AddSliderAt("Frame Count", "300", 2000f, 0f);
            AddCheck("Show Stats for 'current frame'", false);
            AddDrop("Default recording state", "Enabled",
                new[] { "Remember", "Enabled", "Disabled" });
            AddDrop("Default editor target mode on start", "Play Mode",
                new[] { "Play Mode", "Edit Mode" });
            AddText("Custom connection ID", "");
            _rows.Add(new Row
            {
                Kind = "notebar",
                Label = "Connection ID cannot contain '*', '.' or be more than 26 characters and will be converted to underscores."
            });
        }

        private void BuildAssetPipeline()
        {
            AddDrop("Auto Refresh", "Enabled",
                new[] { "Disabled", "Enabled", "Enabled Outside Playmode" });
            _rows.Add(new Row
            {
                Kind = "sliderlink", Key = "t:Import Worker Count %",
                Label = "Import Worker Count %", Value = "25"
            });
            AddCheck("Directory Monitoring", true);
            AddCheck("Compress Textures on Import", true);
            AddCheck("Verify Saving Assets", false);
            AddCheck("Show Enter Safe Mode Dialog", true);
            AddSpacer();
            _rows.Add(new Row { Kind = "linkhead", Label = "Tuanjie Accelerator (Cache Server)" });
            AddDrop("Default Mode", "Disabled", new[] { "Disabled", "Enabled" });
            AddText("Default IP address", "");
            AddButton("Check Connection");
        }

        private void BuildColors()
        {
            AddGroupHead("Animation", false);
            AddColor("Property Animated", Color.FromArgb(138, 217, 255));
            AddColor("Property Candidate", Color.FromArgb(255, 171, 110));
            AddColor("Property Recorded", Color.FromArgb(255, 128, 128));

            AddGroupHead("Cloth", false);
            AddColor("Brush Color 2", Color.FromArgb(0, 0, 0));
            AddColor("Selected Self or Inter Collision Particle Color", Color.FromArgb(64, 160, 255));
            AddColor("Self or Inter Collision Particle Color 2", Color.FromArgb(145, 244, 139));
            AddColor("Unselected Self or Inter Collision Particle Color", Color.FromArgb(26, 26, 26));

            AddGroupHead("General", false);
            AddColor("Playmode tint", Color.FromArgb(204, 204, 204));

            AddGroupHead("Scene", false);
            AddColor("Background", Color.FromArgb(71, 71, 71));
            AddColor("Background for Prefabs", Color.FromArgb(34, 59, 84));
            AddColor("Center Axis", Color.FromArgb(204, 204, 204));
            AddColor("Constrain Proportions Scale Handle", Color.FromArgb(190, 190, 190));
            AddColor("Contribute GI: Off / Receive GI: Light Probes", Color.FromArgb(229, 203, 132));
            AddColor("Contribute GI: On / Receive GI: Light Probes", Color.FromArgb(221, 115, 91));
            AddColor("Contribute GI: On / Receive GI: Lightmap", Color.FromArgb(89, 148, 161));
            AddColor("Contribute GI: Off / Receive GI: Lightmaps", Color.FromArgb(128, 128, 128));

            AddGroupHead("Grid", false);
            AddColor("Guide Line", Color.FromArgb(255, 255, 255));
            AddColor("Grid Component", Color.FromArgb(128, 128, 128));

            AddGroupHead("Material Validation", false);
            AddColor("Material Validator Pure Metal", Color.FromArgb(255, 255, 0));
            AddColor("Material Validator Value Too High", Color.FromArgb(0, 0, 255));
            AddColor("Material Validator Value Too Low", Color.FromArgb(255, 0, 0));
            AddColor("Preselection Highlight", Color.FromArgb(201, 200, 144));

            AddGroupHead("Selected", false);
            AddColor("Selected Axis", Color.FromArgb(246, 242, 50));
            AddColor("Selected Children Outline", Color.FromArgb(94, 119, 155));
            AddColor("Selected Material Highlight", Color.FromArgb(200, 0, 0));
            AddColor("Selected Outline", Color.FromArgb(255, 102, 0));
            AddColor("UI Collider Handle", Color.FromArgb(145, 244, 139));

            AddGroupHead("Wireframe", false);
            AddColor("Wireframe", Color.FromArgb(0, 0, 0));
            AddColor("Wireframe Overlay", Color.FromArgb(0, 0, 0));
            AddColor("Wireframe Selected", Color.FromArgb(94, 119, 155));

            AddColor("X Axis", Color.FromArgb(219, 62, 29));
            AddColor("Y Axis", Color.FromArgb(154, 243, 72));
            AddColor("Z Axis", Color.FromArgb(58, 122, 248));

            AddGroupHead("Trail Renderer", false);
            AddColor("Bounds", Color.FromArgb(255, 235, 4));
            AddColor("Shape Gizmos", Color.FromArgb(148, 229, 255));

            AddSpacer();
            AddButton("Use Defaults");
        }

        private void BuildDiagnostics()
        {
            _rows.Add(new Row { Kind = "diag" });
        }

        private void BuildExternalTools()
        {
            AddDrop("External Script Editor", "Visual Studio 2019 (16.11.34729)",
                new[] { "Open by file extension", "Visual Studio 2019 (16.11.34729)",
                        "Visual Studio Community 2022 (17.10.4)", "Visual Studio Code (1.86.2)", "Browse..." });
            _rows.Add(new Row { Kind = "divider" });
            _rows.Add(new Row { Kind = "labelrow", Label = "Generate .csproj files for:" });
            AddCheck("Embedded packages", true, Px(18));
            AddCheck("Local packages", false, Px(18));
            AddCheck("Registry packages", false, Px(18));
            AddCheck("Git packages", false, Px(18));
            AddCheck("Built-in packages", false, Px(18));
            AddCheck("Local tarball", false, Px(18));
            AddCheck("Packages from unknown sources", false, Px(18));
            AddCheck("Player projects", false, Px(18));
            _rows.Add(new Row { Kind = "regen", Label = "Regenerate project files" });
            _rows.Add(new Row { Kind = "divider" });
            AddDrop("Image application", "Open by file extension",
                new[] { "Open by file extension", "Browse..." });
            AddDrop("Revision Control Diff/Merge", "Open by file extension.",
                new[] { "Open by file extension.", "Browse..." });
            _rows.Add(new Row { Kind = "textbtn", Key = "t:Tool Path", Label = "Tool Path", Value = "", Options = new[] { "Browse..." } });
            AddText("Two-way diff command line", "");
            AddText("Three-way diff command line", "");
            AddText("Merge arguments", "");
            _rows.Add(new Row
            {
                Kind = "notebox",
                Label = "No supported VCS diff tools were found. Please set up a custom tool or install one of the following tools:\n" +
                        "- TkDiff\n- kdiff3\n- Araxis Merge\n- P4Merge\n- WinMerge\n- Meld\n- Beyond Compare 4"
            });
        }

        private void BuildGICache()
        {
            _rows.Add(new Row
            {
                Kind = "slider", Key = "s:Maximum Cache Size (GB)",
                Label = "Maximum Cache Size (GB)", Value = "10", Max = 1000f,
                Ratio = 0.03f, Plain = true
            });
            AddCheck("Custom cache location", false);
            AddCheck("Cache compression", true);
            AddButton("Clean Cache");
            _rows.Add(new Row { Kind = "hint", Label = "Cache Size is 253.5 kB" });
            _rows.Add(new Row { Kind = "hint", Label = "Cache Folder Location:" });
            _rows.Add(new Row { Kind = "hint", Label = @"C:\Users\Administrator\AppData\LocalLow\Tuanjie\Caches\GICache" });
        }

        private void BuildJobs()
        {
            _rows.Add(new Row { Kind = "hint", Label = "For safety, these values are reset on editor restart." });
            AddCheck("Use Job Threads", true);
            AddCheck("Enable Jobs Debugger", true);
            AddDrop("Leak Detection Level", "Enabled",
                new[] { "Disabled", "Enabled", "Enabled With Stack Trace" });
        }

        private void BuildLanguages()
        {
            AddCheck("Editor Language (Experimental)", true);
            AddDrop("Editor language", "English", new[] { "English", "简体中文 (Experimental)" });
            AddCheck("Localize compiler messages", true);
        }

        private void BuildPackageManager()
        {
            _rows.Add(new Row { Kind = "pkg" });
        }

        private void BuildSceneView()
        {
            AddGroupHead("General", false);
            AddCheck("Create Objects at Origin", false);
            AddCheck("Create Objects with Constrained Proportions", false);
            AddCheck("Auto-Hide Gizmos", false);
            AddCheck("Refresh the Scene view only when the Editor is in focus", false);
            AddGroupHead("Handles", false);
            _rows.Add(new Row
            {
                Kind = "slider", Key = "s:Line Thickness",
                Label = "Line Thickness", Value = "2", Max = 10f,
                Ratio = 0.375f, Plain = true
            });
            AddGroupHead("Search", false);
            AddCheck("Enable filtering while searching", true);
            AddCheck("Enable filtering while editing LOD groups", true);
        }

        private void BuildSceneTemplate()
        {
            AddDrop("Default Scene", "Default Button", new[] { "Scene Template", "Default Button" });
        }

        private void BuildSearch()
        {
            AddCheck("Track the current selection in the search view:", true);
            AddCheck("Generate an asset preview thumbnail for found items", true);
            AddCheck("Refresh Search views in Play Mode", false);
            _rows.Add(new Row
            {
                Kind = "slider", Key = "s:Select the typing debounce threshold (ms)",
                Label = "Select the typing debounce threshold (ms)", Value = "250",
                Max = 1000f, Ratio = 0.3f, Plain = true
            });
            AddGroupHead("Provider Settings", false);
            string[][] providers =
            {
                new[] { "Project (p)", "Select object(s) in scene..." },
                new[] { "Hierarchy (h)", "Execute shortcut" },
                new[] { "Menu (m)", "Open project settings" },
                new[] { "Settings (set)", "No actions available" },
                new[] { "Asset Database (adb)", "No actions available" },
                new[] { "Calculator (c)", "Execute method" },
                new[] { "File (files)", "Open in Package Manager" },
                new[] { "Static API (api)", "Profile..." },
                new[] { "Packages (pkg)", "Open" },
                new[] { "Performance Trackers (perf)", "Open Unity Asset Store" },
                new[] { "Profiler Markers (profile)", "Copy to the clipboard" },
                new[] { "Asset Store (store)", "Copy to the clipboard" },
                new[] { "Logs (log)", "Open console log file" }
            };
            foreach (string[] p in providers)
                _rows.Add(new Row { Kind = "provider", Label = p[0], Value = p[1] });
            AddButton("Reset Providers Settings");
            AddGroupHead("Search Engines", false);
            AddDrop("Object Selector", "Classic", new[] { "Classic", "Advanced" });
            AddDrop("Project", "Classic", new[] { "Classic", "Advanced" });
            AddDrop("Scene", "Classic", new[] { "Classic", "Advanced" });
        }

        private void BuildIndexing()
        {
            _rows.Add(new Row
            {
                Kind = "warnbar",
                Label = "Any changes here requires to restart the editor to take effect."
            });
            _rows.Add(new Row { Kind = "custombar", Label = "Custom Indexers" });
            _rows.Add(new Row { Kind = "widlabel", Label = "Ignored properties (Use line break or ; to separate tokens)" });
            _rows.Add(new Row
            {
                Kind = "textarea", Key = "t:Ignored properties",
                Value = "id;name;classname;imagecontentshash"
            });
        }

        private void BuildTimeline()
        {
            _rows.Add(new Row { Kind = "sectionlabel", Label = "Timeline Editor Settings" });
            AddDrop("Time Unit", "Frames", new[] { "Frames", "Timecode", "Seconds" });
            AddDrop("Playback Scrolling Mode", "None", new[] { "None", "Pan", "Smooth" });
            AddCheck("Show Audio Waveforms", true);
            AddCheck("Allow Audio Scrubbing", false);
            AddCheck("Snap To Frame", true);
            AddDrop("Edge Snap", "None", new[] { "None", "Pan", "Smooth" });
            AddCheck("Playback Locked To Frame", false);
        }

        private void BuildUIScaling()
        {
            _rows.Add(new Row { Kind = "sectionlabel", Label = "Editor Icons and Text scaling" });
            AddCheck("Use default desktop setting", true);
            _rows.Add(new Row { Kind = "labelvalue", Label = "Current scaling", Value = "100%" });
            AddDrop("Use custom scaling value", "100%",
                new[] { "100%", "125%", "150%", "175%", "200%" });
        }

        private void BuildVisualScripting()
        {
            AddGroupHead("Core", false);
            AddVSCheck("Dim Inactive Nodes", true);
            AddVSCheck("Dim Incompatible Nodes", true);
            AddVSCheck("Show Variables Help", true);
            AddVSCheck("Create Scene Variables", true);
            AddVSCheck("Show Grid", true);
            AddVSCheck("Snap To Grid", false);
            AddVSSlider("Pan Speed", "5", 0.02f);
            AddVSSlider("Drag Pan Speed", "5", 0.37f);
            AddVSSlider("Zoom Speed", "0.025", 0.21f);
            AddVSSlider("Overview Smoothing", "0.25", 0.21f);
            AddVSCheck("Carry Children", false);
            AddVSCheck("Disable Playmode Tint", true);
            AddVSDrop("Control Scheme", "Default", new[] { "Default", "Alternate" });
            AddVSCheck("Clear Graph Selection", false);
            AddVSCheck("Human Naming", true);
            AddVSText("Max Search Results", "100");
            AddVSCheck("Group Inherited Members", true);
            AddVSCheck("Developer Mode", false);
            AddVSCheck("AOT Safe Mode", true);

            AddGroupHead("Script Graphs", false);
            AddVSCheck("Update Nodes Automatically", false);
            AddVSCheck("Predict Potential Null References", true);
            AddVSCheck("Predict Potential Missing Components", true);
            AddVSCheck("Show Connection Values", true);
            AddVSCheck("Predict Connection Values", false);
            AddVSCheck("Hide Port Labels", true);
            AddVSCheck("Animate Control Connections", true);
            AddVSCheck("Animate Value Connections", true);
            AddVSCheck("Skip Context Menu", false);

            AddGroupHead("State Graphs", false);
            string[] reveal =
            {
                "Never", "Always", "On Hover", "On Hover With Alt", "When Selected",
                "On Hover Or Selected", "On Hover With Alt Or Selected"
            };
            AddVSDrop("States Reveal", "Always", reveal);
            AddVSDrop("Transitions Reveal", "On Hover With Alt", reveal);
            AddVSCheck("Transitions End Arrow", false);
            AddVSCheck("Animate Transitions", false);
            AddButton("Reset To Defaults");
        }

        private void AddVSCheck(string label, bool initial)
        {
            AddCheck(label, initial);
            _rows[_rows.Count - 1].Icon = true;
        }

        private void AddVSDrop(string label, string value, string[] options)
        {
            AddDrop(label, value, options);
            _rows[_rows.Count - 1].Icon = true;
        }

        private void AddVSSlider(string label, string value, float ratio)
        {
            _rows.Add(new Row
            {
                Kind = "slider", Key = "s:" + label, Label = label,
                Value = value, Ratio = ratio, Icon = true
            });
        }

        private void AddVSText(string label, string value)
        {
            AddText(label, value);
            _rows[_rows.Count - 1].Icon = true;
        }

        private void AddCheck(string label, bool initial, int indent = 0)
        {
            string key = "c:" + label;
            bool val;
            if (!_checks.TryGetValue(key, out val)) { val = initial; _checks[key] = val; }
            _rows.Add(new Row { Kind = "check", Key = key, Label = label, Indent = indent });
        }

        private void AddDrop(string label, string initial, string[] options, int indent = 0)
        {
            string key = "d:" + label;
            string val;
            if (!_texts.TryGetValue(key, out val)) { val = initial; _texts[key] = val; }
            _rows.Add(new Row
            {
                Kind = "drop", Key = key, Label = label, Value = val,
                Options = options, Indent = indent
            });
        }

        private void AddText(string label, string initial)
        {
            string key = "t:" + label;
            string val;
            if (!_texts.TryGetValue(key, out val)) { val = initial; _texts[key] = val; }
            _rows.Add(new Row { Kind = "text", Key = key, Label = label, Value = val });
        }

        private void AddColor(string label, Color color)
        {
            _rows.Add(new Row { Kind = "color", Key = "col:" + label, Label = label, SWColor = color });
        }

        private void AddSlider(string label, string value, float max)
        {
            float v;
            float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
            float ratio = max <= 0 ? 0f : Math.Max(0f, Math.Min(1f, v / max));
            _rows.Add(new Row
            {
                Kind = "slider", Key = "s:" + label, Label = label,
                Value = value, Max = max, Ratio = ratio
            });
        }

        private void AddSliderAt(string label, string value, float max, float ratio)
        {
            _rows.Add(new Row
            {
                Kind = "slider", Key = "s:" + label, Label = label,
                Value = value, Max = max, Ratio = Math.Max(0f, Math.Min(1f, ratio))
            });
        }

        private void AddAxis3(string label, string x, string y, string z)
        {
            _rows.Add(new Row { Kind = "axis3", Label = label, Axis = new[] { x, y, z } });
        }

        private void AddGroupHead(string label, bool triangle)
        {
            _rows.Add(new Row { Kind = "grouphead", Label = label, Triangle = triangle });
        }

        private void AddSpacer()
        {
            _rows.Add(new Row { Kind = "spacer" });
        }

        private void AddButton(string label)
        {
            _rows.Add(new Row { Kind = "button", Label = label });
        }

        private void AddWideButton(string label)
        {
            _rows.Add(new Row { Kind = "widebutton", Label = label });
        }

        private int RowHeight(Row r)
        {
            switch (r.Kind)
            {
                case "header": return Px(28);
                case "grouphead": return Px(18);
                case "spacer": return Px(8);
                case "tools": return Px(150);
                case "widebutton": return Px(20);
                case "button": return Px(20);
                case "threebuttons": return Px(24);
                case "linkhead": return Px(24);
                case "notebar": return Px(26);
                case "divider": return Px(9);
                case "labelrow": return Px(18);
                case "hint": return Px(18);
                case "regen": return Px(20);
                case "textbtn": return Px(18);
                case "notebox": return Px(128);
                case "diag": return Px(260);
                case "pkg": return Px(170);
                case "provider": return Px(18);
                case "warnbar": return Px(24);
                case "custombar": return Px(20);
                case "widlabel": return Px(18);
                case "textarea": return Px(90);
                case "sectionlabel": return Px(22);
                case "labelvalue": return Px(18);
                default: return Px(18);
            }
        }

        private void SetCategory(string name)
        {
            if (name == _selected) return;
            _selected = name;
            _openDrop = null;
            _editRow = null;
            _dragSlider = null;
            _texts.Clear();
            _checks.Clear();
            _scroll = 0;
            BuildRows();
            Invalidate();
        }

        // ==================== 绘制 ====================

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Bg);

            using (var b = new SolidBrush(Bg))
                g.FillRectangle(b, _rPage);
            PaintPage(g);
            PaintScrollbar(g);

            var head = new Rectangle(_rPage.Left, _rPage.Top, _rPage.Width, Px(34));
            using (var b = new SolidBrush(HeaderBg))
                g.FillRectangle(b, head);
            using (var p = new Pen(Color.FromArgb(46, 46, 46)))
                g.DrawLine(p, head.Left, head.Bottom, head.Right, head.Bottom);
            TextRenderer.DrawText(g, _selected, _fontPage,
                new Rectangle(head.Left + Px(14), head.Top, head.Width - Px(28), head.Height),
                Color.FromArgb(240, 240, 240),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            if (_selected == "External Tools")
                TextRenderer.DrawText(g, "Visual Studio Editor v2.0.22 enabled", _fontSmall,
                    new Rectangle(head.Left, head.Top, head.Width - Px(12), head.Height),
                    DimText,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            using (var b = new SolidBrush(TitleBg))
                g.FillRectangle(b, _rTitle);
            using (var p = new Pen(Color.FromArgb(38, 38, 38)))
                g.DrawLine(p, 0, _rTitle.Bottom - 1, _rTitle.Right, _rTitle.Bottom - 1);
            TextRenderer.DrawText(g, "Preferences", _fontTitle,
                new Rectangle(Px(10), _rTitle.Top, _rTitle.Width - Px(60), _rTitle.Height),
                Color.FromArgb(226, 226, 226),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);

            if (_hot == "close")
                using (var b = new SolidBrush(Color.FromArgb(196, 43, 28)))
                    g.FillRectangle(b, _rClose);
            using (var p = new Pen(_hot == "close" ? Color.White : Color.FromArgb(200, 200, 200), 1.4f))
            {
                int cx = _rClose.Left + _rClose.Width / 2;
                int cy = _rClose.Top + _rClose.Height / 2;
                g.DrawLine(p, cx - 5, cy - 5, cx + 5, cy + 5);
                g.DrawLine(p, cx + 5, cy - 5, cx - 5, cy + 5);
            }

            using (var b = new SolidBrush(SideBg))
                g.FillRectangle(b, _rSide);
            using (var p = new Pen(Color.FromArgb(36, 36, 36)))
                g.DrawLine(p, _rSide.Right - 1, _rSide.Top, _rSide.Right - 1, _rSide.Bottom);

            for (int i = 0; i < _catRects.Length && i < _cats.Count; i++)
            {
                Rectangle r = _catRects[i];
                CatItem it = _cats[i];
                bool sel = !it.IsGroup && it.Name == _selected;
                if (sel)
                {
                    using (var b = new SolidBrush(Accent))
                        g.FillRectangle(b, r);
                }
                else if (_hot == "cat:" + i)
                {
                    using (var b = new SolidBrush(Color.FromArgb(62, 62, 62)))
                        g.FillRectangle(b, r);
                }

                int tx;
                if (it.IsGroup)
                {
                    DrawFoldout(g, new Rectangle(r.Left + Px(8), r.Top, Px(14), r.Height), it.Open);
                    tx = r.Left + Px(24);
                }
                else
                {
                    tx = r.Left + (it.Indent > 0 ? Px(28) : Px(16));
                }

                TextRenderer.DrawText(g, it.Name, _font,
                    new Rectangle(tx, r.Top, r.Right - tx - Px(4), r.Height),
                    sel ? Color.White : TextColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }

            if (_openDrop != null && !_popupRect.IsEmpty)
                PaintPopup(g);
        }

        private void PaintPage(Graphics g)
        {
            int y = RowsTop - _scroll;
            var clip = new Rectangle(_rPage.Left, RowsTop, _rPage.Width, _rPage.Bottom - RowsTop);
            g.SetClip(clip);
            for (int i = 0; i < _rows.Count; i++)
            {
                Row r = _rows[i];
                int h = RowHeight(r);
                r.Rect = new Rectangle(_rPage.Left, y, _rPage.Width, h);
                int lx = LabelX + r.Indent;

                switch (r.Kind)
                {
                    case "header":
                        TextRenderer.DrawText(g, r.Label, _fontBold,
                            new Rectangle(LabelX, y, _rPage.Width - Px(28), h),
                            Color.FromArgb(210, 210, 210),
                            TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.NoPadding);
                        break;

                    case "grouphead":
                        {
                            int tx = LabelX;
                            if (r.Triangle)
                            {
                                DrawFoldout(g, new Rectangle(LabelX, y, Px(14), h), true);
                                tx += Px(16);
                            }
                            TextRenderer.DrawText(g, r.Label, _fontBold,
                                new Rectangle(tx, y, _rPage.Right - tx - Px(12), h),
                                GroupText,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;

                    case "check":
                        {
                            var box = new Rectangle(ControlX, y + (h - Px(13)) / 2, Px(13), Px(13));
                            r.Field = box;
                            DrawLabel(g, r, lx, y, h);
                            DrawCheckbox(g, box, GetCheck(r), _hot == "ctl:" + i);
                        }
                        break;

                    case "drop":
                        {
                            DrawLabel(g, r, lx, y, h);
                            r.Field = new Rectangle(ControlX, y + (h - Px(17)) / 2,
                                _rPage.Right - Px(12) - ControlX, Px(17));
                            DrawDropdown(g, r, _hot == "ctl:" + i);
                        }
                        break;

                    case "text":
                        {
                            DrawLabel(g, r, lx, y, h);
                            r.Field = new Rectangle(ControlX, y + (h - Px(17)) / 2,
                                _rPage.Right - Px(12) - ControlX, Px(17));
                            bool editing = r == _editRow;
                            using (var b = new SolidBrush(FieldBg))
                                g.FillRectangle(b, r.Field);
                            using (var p = new Pen(editing ? HoverBorder : FieldBorder))
                                g.DrawRectangle(p, r.Field.Left, r.Field.Top, r.Field.Width - 1, r.Field.Height - 1);
                            TextRenderer.DrawText(g, editing ? _editText : r.Value, _font,
                                new Rectangle(r.Field.Left + Px(6), r.Field.Top,
                                    r.Field.Width - Px(12), r.Field.Height),
                                editing ? Color.White : FieldText,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;

                    case "color":
                        {
                            DrawLabel(g, r, lx, y, h);
                            int barH = Px(11);
                            var bar = new Rectangle(ControlX, y + (h - barH) / 2,
                                _rPage.Right - Px(12) - ControlX, barH);
                            r.Field = bar;
                            using (var b = new SolidBrush(r.SWColor))
                                g.FillRectangle(b, bar);
                            using (var p = new Pen(Color.FromArgb(30, 30, 30)))
                                g.DrawRectangle(p, bar.Left, bar.Top, bar.Width - 1, bar.Height - 1);
                            DrawEyedropper(g, new Rectangle(bar.Right - Px(17), bar.Top, Px(17), bar.Height));
                        }
                        break;

                    case "slider":
                        {
                            DrawLabel(g, r, lx, y, h);
                            int cy = y + h / 2;
                            if (r.Plain)
                            {
                                int trackLeft = ControlX;
                                int trackRight = _rPage.Right - Px(12) - Px(30);
                                int trackW = Math.Max(Px(10), trackRight - trackLeft);
                                r.Track = new Rectangle(trackLeft, cy - Px(1), trackW, Px(2));
                                using (var b = new SolidBrush(Color.FromArgb(92, 92, 92)))
                                    g.FillRectangle(b, r.Track);
                                int hx = trackLeft + (int)Math.Round(trackW * Math.Max(0f, Math.Min(1f, r.Ratio)));
                                using (var b = new SolidBrush(_hot == "ctl:" + i
                                    ? Color.FromArgb(226, 226, 226) : Color.FromArgb(178, 178, 178)))
                                    g.FillEllipse(b, hx - Px(4), cy - Px(4), Px(8), Px(8));
                                TextRenderer.DrawText(g, r.Value, _font,
                                    new Rectangle(trackRight + Px(2), y, Px(28), h),
                                    FieldText,
                                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                                r.Field = new Rectangle(trackLeft, y, trackW, h);
                            }
                            else
                            {
                                int boxW = Px(42);
                                var box = new Rectangle(_rPage.Right - Px(12) - boxW, y + (h - Px(17)) / 2,
                                    boxW, Px(17));
                                int trackLeft = ControlX;
                                int trackRight = box.Left - Px(8);
                                int trackW = Math.Max(Px(10), trackRight - trackLeft);
                                r.Track = new Rectangle(trackLeft, cy - Px(1), trackW, Px(2));
                                using (var b = new SolidBrush(Color.FromArgb(92, 92, 92)))
                                    g.FillRectangle(b, r.Track);
                                int hx = trackLeft + (int)Math.Round(trackW * Math.Max(0f, Math.Min(1f, r.Ratio)));
                                using (var b = new SolidBrush(_hot == "ctl:" + i
                                    ? Color.FromArgb(226, 226, 226) : Color.FromArgb(178, 178, 178)))
                                    g.FillEllipse(b, hx - Px(4), cy - Px(4), Px(8), Px(8));

                                using (var b = new SolidBrush(FieldBg))
                                    g.FillRectangle(b, box);
                                using (var p = new Pen(FieldBorder))
                                    g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                                TextRenderer.DrawText(g, r.Value, _font,
                                    new Rectangle(box.Left + Px(2), box.Top, box.Width - Px(8), box.Height),
                                    FieldText,
                                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                                r.Field = Rectangle.Union(
                                    new Rectangle(trackLeft, y, trackW, h), box);
                            }
                        }
                        break;

                    case "axis3":
                        {
                            DrawLabel(g, r, lx, y, h);
                            int totalW = _rPage.Right - Px(12) - ControlX;
                            int gap = Px(6);
                            int segW = (totalW - gap * 2) / 3;
                            for (int k = 0; k < 3; k++)
                            {
                                int sx = ControlX + k * (segW + gap);
                                string axis = k == 0 ? "X" : k == 1 ? "Y" : "Z";
                                TextRenderer.DrawText(g, axis, _font,
                                    new Rectangle(sx, y, Px(14), h),
                                    Color.FromArgb(190, 190, 190),
                                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                                var box = new Rectangle(sx + Px(14), y + (h - Px(17)) / 2,
                                    segW - Px(14), Px(17));
                                using (var b = new SolidBrush(FieldBg))
                                    g.FillRectangle(b, box);
                                using (var p = new Pen(FieldBorder))
                                    g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                                TextRenderer.DrawText(g, r.Axis[k], _font,
                                    new Rectangle(box.Left + Px(5), box.Top, box.Width - Px(10), box.Height),
                                    FieldText,
                                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            }
                            r.Field = new Rectangle(ControlX, y, totalW, h);
                        }
                        break;

                    case "button":
                        {
                            int tw = TextRenderer.MeasureText(r.Label, _font, new Size(10000, 100),
                                TextFormatFlags.NoPadding).Width;
                            var rect = new Rectangle(LabelX, y + (h - Px(17)) / 2,
                                tw + Px(18), Px(17));
                            r.Field = rect;
                            DrawSmallButton(g, rect, r.Label, _hot == "ctl:" + i);
                        }
                        break;

                    case "widebutton":
                        {
                            var rect = new Rectangle(ControlX, y + (h - Px(17)) / 2,
                                _rPage.Right - Px(12) - ControlX, Px(17));
                            r.Field = rect;
                            DrawSmallButton(g, rect, r.Label, _hot == "ctl:" + i);
                        }
                        break;

                    case "threebuttons":
                        {
                            int left = LabelX, right = _rPage.Right - Px(12);
                            int gap = Px(6);
                            int bw = (right - left - gap * 2) / 3;
                            int by = y + (h - Px(17)) / 2;
                            for (int k = 0; k < 3; k++)
                                DrawSmallButton(g, new Rectangle(left + k * (bw + gap), by, bw, Px(17)),
                                    r.Axis[k], false);
                        }
                        break;

                    case "sliderlink":
                        {
                            DrawLabel(g, r, lx, y, h);
                            int linkW = Px(82);
                            var box = new Rectangle(ControlX, y + (h - Px(17)) / 2,
                                _rPage.Right - Px(12) - linkW - Px(8) - ControlX, Px(17));
                            r.Field = box;
                            using (var b = new SolidBrush(FieldBg))
                                g.FillRectangle(b, box);
                            using (var p = new Pen(FieldBorder))
                                g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                            TextRenderer.DrawText(g, r.Value, _font,
                                new Rectangle(box.Left + Px(6), box.Top, box.Width - Px(12), box.Height),
                                FieldText,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            DrawLink(g, "Learn more...",
                                new Rectangle(box.Right + Px(8), y, linkW, h));
                        }
                        break;

                    case "linkhead":
                        {
                            int linkW = Px(82);
                            TextRenderer.DrawText(g, r.Label, _fontBold,
                                new Rectangle(LabelX, y,
                                    _rPage.Right - Px(12) - linkW - Px(8) - LabelX, h),
                                LinkBlue,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            DrawLink(g, "Learn more...",
                                new Rectangle(_rPage.Right - Px(12) - linkW, y, linkW, h));
                        }
                        break;

                    case "notebar":
                        {
                            var bar = new Rectangle(_rPage.Left + Px(12), y + Px(2),
                                _rPage.Width - Px(20), h - Px(4));
                            using (var b = new SolidBrush(NoteBarBg))
                                g.FillRectangle(b, bar);
                            var icon = new Rectangle(bar.Left + Px(6),
                                bar.Top + (bar.Height - Px(15)) / 2, Px(15), Px(15));
                            FillRoundRect(g, icon, Color.FromArgb(240, 240, 240), Px(3));
                            TextRenderer.DrawText(g, "!", _fontBold,
                                new Rectangle(icon.Left, icon.Top, icon.Width, icon.Height),
                                Color.FromArgb(40, 40, 40),
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                TextFormatFlags.NoPadding);
                            TextRenderer.DrawText(g, r.Label, _font,
                                new Rectangle(bar.Left + Px(28), bar.Top,
                                    bar.Width - Px(34), bar.Height),
                                Color.FromArgb(178, 178, 178),
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                        }
                        break;

                    case "tools":
                        PaintTools(g, r);
                        break;

                    case "pkg":
                        {
                            DrawFoldout(g, new Rectangle(LabelX, y, Px(14), Px(18)), true);
                            TextRenderer.DrawText(g, "Cache Management", _fontBold,
                                new Rectangle(LabelX + Px(16), y, _rPage.Right - LabelX - Px(28), Px(18)),
                                GroupText,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                            var panel = new Rectangle(LabelX, y + Px(20),
                                _rPage.Right - Px(12) - LabelX, Px(136));
                            using (var b = new SolidBrush(Color.FromArgb(48, 48, 48)))
                                g.FillRectangle(b, panel);
                            using (var p = new Pen(FieldBorder))
                                g.DrawRectangle(p, panel.Left, panel.Top, panel.Width - 1, panel.Height - 1);

                            int px = panel.Left + Px(8);
                            int pw = panel.Width - Px(16);
                            int py = panel.Top + Px(6);
                            DrawPkgSection(g, px, py, pw, "Packages",
                                @"C:\Users\Administrator\AppData\Local\Tuanjie\cache");
                            DrawPkgSection(g, px, py + Px(52), pw, "My Assets",
                                @"C:\Users\Administrator\AppData\Roaming\Tuanjie");
                            TextRenderer.DrawText(g,
                                "Your assets will be stored in Asset Store-5.x subfolder.", _fontSmall,
                                new Rectangle(px, panel.Top + Px(116), pw, Px(14)),
                                DimText,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;

                    case "provider":
                        {
                            DrawLabel(g, r, lx, y, h);
                            int bx = ControlX;
                            int by = y + (h - Px(14)) / 2;
                            DrawSmallArrowButton(g, new Rectangle(bx, by, Px(14), Px(14)), true);
                            DrawSmallArrowButton(g, new Rectangle(bx + Px(16), by, Px(14), Px(14)), false);
                            var box = new Rectangle(bx + Px(36), y + (h - Px(16)) / 2,
                                _rPage.Right - Px(12) - (bx + Px(36)), Px(16));
                            using (var b = new SolidBrush(FieldBg))
                                g.FillRectangle(b, box);
                            using (var p = new Pen(FieldBorder))
                                g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                            TextRenderer.DrawText(g, r.Value, _font,
                                new Rectangle(box.Left + Px(6), box.Top, box.Width - Px(24), box.Height),
                                FieldText,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            float cx = box.Right - Px(11);
                            float cy = box.Top + box.Height / 2f;
                            using (var b = new SolidBrush(Color.FromArgb(168, 168, 168)))
                                g.FillPolygon(b, new[]
                                {
                                    new PointF(cx - Px(4), cy - Px(2)),
                                    new PointF(cx + Px(4), cy - Px(2)),
                                    new PointF(cx, cy + Px(3))
                                });
                        }
                        break;

                    case "warnbar":
                        {
                            var box = new Rectangle(LabelX, y + Px(2),
                                _rPage.Right - Px(12) - LabelX, h - Px(4));
                            using (var b = new SolidBrush(Color.FromArgb(48, 48, 48)))
                                g.FillRectangle(b, box);
                            using (var p = new Pen(FieldBorder))
                                g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                            int ix = box.Left + Px(8);
                            int iy = box.Top + (box.Height - Px(13)) / 2;
                            using (var b = new SolidBrush(Color.FromArgb(240, 200, 50)))
                                g.FillPolygon(b, new[]
                                {
                                    new Point(ix + Px(7), iy),
                                    new Point(ix, iy + Px(13)),
                                    new Point(ix + Px(14), iy + Px(13))
                                });
                            TextRenderer.DrawText(g, "!", _fontBold,
                                new Rectangle(ix + Px(4), iy + Px(1), Px(8), Px(11)),
                                Color.FromArgb(40, 40, 40),
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                TextFormatFlags.NoPadding);
                            TextRenderer.DrawText(g, r.Label, _font,
                                new Rectangle(ix + Px(22), box.Top, box.Width - Px(30), box.Height),
                                TextColor,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                        }
                        break;

                    case "custombar":
                        {
                            var box = new Rectangle(LabelX, y,
                                _rPage.Right - Px(12) - LabelX, h);
                            using (var b = new SolidBrush(Color.FromArgb(38, 38, 38)))
                                g.FillRectangle(b, box);
                            TextRenderer.DrawText(g, r.Label, _font,
                                new Rectangle(box.Left + Px(8), box.Top, box.Width - Px(16), box.Height),
                                Color.FromArgb(190, 190, 190),
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;

                    case "widlabel":
                        TextRenderer.DrawText(g, r.Label, _font,
                            new Rectangle(LabelX, y, _rPage.Right - Px(12) - LabelX, h),
                            TextColor,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        break;

                    case "textarea":
                        {
                            var box = new Rectangle(LabelX, y + Px(1),
                                _rPage.Right - Px(12) - LabelX, h - Px(3));
                            using (var b = new SolidBrush(FieldBg))
                                g.FillRectangle(b, box);
                            using (var p = new Pen(FieldBorder))
                                g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                            TextRenderer.DrawText(g, r.Value, _font,
                                new Rectangle(box.Left + Px(6), box.Top + Px(4), box.Width - Px(12), Px(16)),
                                FieldText,
                                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding);
                        }
                        break;

                    case "sectionlabel":
                        TextRenderer.DrawText(g, r.Label, _fontBold,
                            new Rectangle(LabelX, y, _rPage.Width - Px(24), h),
                            Color.FromArgb(190, 190, 190),
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        break;

                    case "labelvalue":
                        {
                            DrawLabel(g, r, lx, y, h);
                            TextRenderer.DrawText(g, r.Value, _font,
                                new Rectangle(ControlX, y, _rPage.Right - Px(12) - ControlX, h),
                                TextColor,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;

                    case "divider":
                        {
                            using (var p = new Pen(Color.FromArgb(70, 70, 70)))
                                g.DrawLine(p, LabelX, y + h / 2, _rPage.Right - Px(12), y + h / 2);
                        }
                        break;

                    case "labelrow":
                        TextRenderer.DrawText(g, r.Label, _font,
                            new Rectangle(LabelX, y, _rPage.Width - Px(24), h),
                            TextColor,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        break;

                    case "hint":
                        TextRenderer.DrawText(g, r.Label, _font,
                            new Rectangle(LabelX, y, _rPage.Width - Px(24), h),
                            DimText,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                            TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                        break;

                    case "regen":
                        {
                            var rect = new Rectangle(ControlX, y + (h - Px(17)) / 2,
                                _rPage.Right - Px(12) - ControlX, Px(17));
                            r.Field = rect;
                            DrawSmallButton(g, rect, r.Label, _hot == "ctl:" + i);
                            int sepX = rect.Right - Px(18);
                            using (var p = new Pen(Color.FromArgb(56, 56, 56)))
                                g.DrawLine(p, sepX, rect.Top + Px(2), sepX, rect.Bottom - Px(2));
                            float cx = sepX + Px(9);
                            float cy = rect.Top + rect.Height / 2f;
                            using (var b = new SolidBrush(Color.FromArgb(190, 190, 190)))
                                g.FillPolygon(b, new[]
                                {
                                    new PointF(cx - Px(3), cy - Px(1)),
                                    new PointF(cx + Px(3), cy - Px(1)),
                                    new PointF(cx, cy + Px(2))
                                });
                        }
                        break;

                    case "textbtn":
                        {
                            DrawLabel(g, r, lx, y, h);
                            int btnW = Px(58);
                            var box = new Rectangle(ControlX, y + (h - Px(17)) / 2,
                                _rPage.Right - Px(12) - btnW - Px(6) - ControlX, Px(17));
                            using (var b = new SolidBrush(FieldBg))
                                g.FillRectangle(b, box);
                            using (var p = new Pen(FieldBorder))
                                g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                            TextRenderer.DrawText(g, r.Value, _font,
                                new Rectangle(box.Left + Px(6), box.Top, box.Width - Px(12), box.Height),
                                FieldText,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            var btn = new Rectangle(box.Right + Px(6), box.Top, btnW, box.Height);
                            DrawSmallButton(g, btn, r.Options[0], false);
                        }
                        break;

                    case "notebox":
                        {
                            var box = new Rectangle(LabelX, y + Px(2),
                                _rPage.Right - Px(12) - LabelX, h - Px(4));
                            using (var b = new SolidBrush(Color.FromArgb(48, 48, 48)))
                                g.FillRectangle(b, box);
                            using (var p = new Pen(FieldBorder))
                                g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                            string[] lines = r.Label.Split('\n');
                            int lineH = Px(14);
                            int ty = box.Top + Px(4);
                            foreach (string line in lines)
                            {
                                TextRenderer.DrawText(g, line, _font,
                                    new Rectangle(box.Left + Px(6), ty, box.Width - Px(12), lineH),
                                    Color.FromArgb(178, 178, 178),
                                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                    TextFormatFlags.NoPadding);
                                ty += lineH;
                            }
                        }
                        break;

                    case "diag":
                        {
                            int cx = _rPage.Left + _rPage.Width / 2;
                            int top = r.Rect.Top + Px(56);
                            using (var b = new SolidBrush(Color.FromArgb(240, 200, 50)))
                                g.FillPolygon(b, new[]
                                {
                                    new Point(cx, top),
                                    new Point(cx - Px(9), top + Px(16)),
                                    new Point(cx + Px(9), top + Px(16))
                                });
                            TextRenderer.DrawText(g, "!", _fontBold,
                                new Rectangle(cx - Px(6), top + Px(1), Px(12), Px(14)),
                                Color.FromArgb(40, 40, 40),
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                TextFormatFlags.NoPadding);
                            int ty = top + Px(24);
                            TextRenderer.DrawText(g, "Warning!", _fontBold,
                                new Rectangle(_rPage.Left, ty, _rPage.Width, Px(18)),
                                Color.FromArgb(230, 230, 230),
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                TextFormatFlags.NoPadding);
                            ty += Px(20);
                            string[] lines =
                            {
                                "This section contains diagnostic settings used to troubleshoot internal problems in Unity.",
                                "They may cause worse performance and a degraded user experience.",
                                "You should usually not alter the settings in this section unless instructed to by Unity Support."
                            };
                            foreach (string line in lines)
                            {
                                TextRenderer.DrawText(g, line, _font,
                                    new Rectangle(_rPage.Left, ty, _rPage.Width, Px(18)),
                                    Color.FromArgb(178, 178, 178),
                                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                                ty += Px(17);
                            }
                            ty += Px(8);
                            int tw = TextRenderer.MeasureText("I understand, allow me the settings", _font,
                                new Size(10000, 100), TextFormatFlags.NoPadding).Width;
                            var btn = new Rectangle(cx - (tw + Px(24)) / 2, ty, tw + Px(24), Px(18));
                            DrawSmallButton(g, btn, "I understand, allow me the settings", false);
                        }
                        break;

                    case "spacer":
                        break;
                }
                y += h;
            }
            g.ResetClip();
        }

        private int ContentHeight
        {
            get
            {
                int h = 0;
                foreach (Row r in _rows) h += RowHeight(r);
                return h;
            }
        }

        private int ViewHeight { get { return Math.Max(0, _rPage.Bottom - RowsTop); } }

        private void PaintScrollbar(Graphics g)
        {
            int content = ContentHeight, view = ViewHeight;
            if (content <= view || view <= 0) return;
            int trackTop = RowsTop + Px(2);
            int trackH = view - Px(4);
            int x = _rPage.Right - Px(9);
            using (var b = new SolidBrush(Color.FromArgb(52, 52, 52)))
                g.FillRectangle(b, new Rectangle(x, trackTop, Px(6), trackH));
            int thumbH = Math.Max(Px(24), (int)((long)trackH * view / content));
            int maxScroll = content - view;
            int thumbY = trackTop + (maxScroll <= 0 ? 0
                : (int)((long)(trackH - thumbH) * _scroll / maxScroll));
            using (var b = new SolidBrush(Color.FromArgb(90, 90, 90)))
                g.FillRectangle(b, new Rectangle(x, thumbY, Px(6), thumbH));
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int content = ContentHeight, view = ViewHeight;
            if (content <= view) return;
            _scroll -= (e.Delta / 120) * Px(48);
            _scroll = Math.Max(0, Math.Min(content - view, _scroll));
            _openDrop = null;
            Invalidate();
        }

        private void DrawLabel(Graphics g, Row r, int lx, int y, int h)
        {
            if (r.Icon)
            {
                int ix = lx + Px(1);
                int iy = y + h / 2 - Px(4);
                using (var b = new SolidBrush(Color.FromArgb(150, 150, 150)))
                {
                    g.FillEllipse(b, ix + Px(1), iy, Px(5), Px(5));
                    g.FillRectangle(b, ix, iy + Px(6), Px(7), Px(3));
                }
                lx += Px(13);
            }
            TextRenderer.DrawText(g, r.Label, _font,
                new Rectangle(lx, y, Math.Max(Px(10), ControlX - lx - Px(6)), h),
                TextColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private void PaintTools(Graphics g, Row r)
        {
            int left = LabelX, right = _rPage.Right - Px(12);
            int total = right - left;
            int gap = Px(6);
            int midW = Px(180);
            if (midW > total / 3) midW = total / 3;
            int listW = (total - midW - gap * 2) / 2;

            var leftPanel = new Rectangle(left, r.Rect.Top, listW, r.Rect.Height);
            var rightPanel = new Rectangle(right - listW, r.Rect.Top, listW, r.Rect.Height);
            int midX = left + listW + gap;

            PaintToolList(g, leftPanel, LeftTools);
            PaintToolList(g, rightPanel, RightTools);

            DrawSmallButton(g, new Rectangle(midX, r.Rect.Top, midW, Px(18)), "+", false);
            DrawSmallButton(g, new Rectangle(midX, r.Rect.Top + Px(20), midW, Px(18)), "-", false);
        }

        private void PaintToolList(Graphics g, Rectangle panel, string[] tools)
        {
            using (var b = new SolidBrush(ListBg))
                g.FillRectangle(b, panel);

            int pitch = Px(21);
            if (tools.Length > 0 && panel.Height / tools.Length < pitch)
                pitch = Math.Max(Px(14), panel.Height / tools.Length);

            for (int i = 0; i < tools.Length; i++)
            {
                int ty = panel.Top + Px(4) + i * pitch;
                if (ty + Px(15) > panel.Bottom) break;

                using (var p = new Pen(Color.FromArgb(125, 125, 125)))
                {
                    for (int k = 0; k < 3; k++)
                        g.DrawLine(p, panel.Left + Px(5), ty + Px(5) + k * Px(3),
                                      panel.Left + Px(10), ty + Px(5) + k * Px(3));
                }

                using (var b = new SolidBrush(ToolIconColor(i)))
                    g.FillRectangle(b, panel.Left + Px(14), ty + Px(4), Px(8), Px(8));

                TextRenderer.DrawText(g, tools[i], _font,
                    new Rectangle(panel.Left + Px(26), ty, panel.Width - Px(30), Px(16)),
                    Color.FromArgb(215, 215, 215),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }
        }

        private static Color ToolIconColor(int i)
        {
            switch (i % 7)
            {
                case 0: return Color.FromArgb(122, 170, 220);
                case 1: return Color.FromArgb(222, 182, 92);
                case 2: return Color.FromArgb(150, 208, 150);
                case 3: return Color.FromArgb(200, 142, 200);
                case 4: return Color.FromArgb(182, 182, 122);
                case 5: return Color.FromArgb(140, 200, 200);
                default: return Color.FromArgb(222, 150, 150);
            }
        }

        private void DrawLink(Graphics g, string text, Rectangle rect)
        {
            TextRenderer.DrawText(g, text, _font, rect, LinkBlue,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private void FillRoundRect(Graphics g, Rectangle r, Color color, int radius)
        {
            using (var p = new GraphicsPath())
            {
                int d = radius * 2;
                p.AddArc(r.Left, r.Top, d, d, 180, 90);
                p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure();
                using (var b = new SolidBrush(color))
                    g.FillPath(b, p);
            }
        }

        private void DrawSmallButton(Graphics g, Rectangle rect, string text, bool hot)
        {
            using (var b = new SolidBrush(hot ? BtnBgHot : BtnBg))
                g.FillRectangle(b, rect);
            using (var p = new Pen(BtnBorder))
                g.DrawRectangle(p, rect.Left, rect.Top, rect.Width - 1, rect.Height - 1);
            TextRenderer.DrawText(g, text, _font,
                new Rectangle(rect.Left, rect.Top, rect.Width, rect.Height),
                Color.FromArgb(222, 222, 222),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        private void DrawPkgSection(Graphics g, int x, int y, int w, string title, string path)
        {
            TextRenderer.DrawText(g, title, _fontBold,
                new Rectangle(x, y, w, Px(16)),
                Color.FromArgb(220, 220, 220),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "Cache Location", _fontSmall,
                new Rectangle(x, y + Px(16), w, Px(12)),
                DimText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            var box = new Rectangle(x, y + Px(28), w - Px(24), Px(16));
            using (var b = new SolidBrush(FieldBg))
                g.FillRectangle(b, box);
            using (var p = new Pen(FieldBorder))
                g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
            TextRenderer.DrawText(g, path, _font,
                new Rectangle(box.Left + Px(6), box.Top, box.Width - Px(12), box.Height),
                FieldText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            var btn = new Rectangle(box.Right + Px(4), box.Top, Px(20), Px(16));
            using (var b = new SolidBrush(BtnBg))
                g.FillRectangle(b, btn);
            using (var p = new Pen(BtnBorder))
                g.DrawRectangle(p, btn.Left, btn.Top, btn.Width - 1, btn.Height - 1);
            using (var b = new SolidBrush(Color.FromArgb(196, 196, 196)))
            {
                g.FillRectangle(b, btn.Left + Px(5), btn.Top + Px(6), Px(4), Px(5));
                g.FillRectangle(b, btn.Left + Px(9), btn.Top + Px(6), Px(3), Px(5));
                g.FillRectangle(b, btn.Left + Px(5), btn.Top + Px(5), Px(10), Px(2));
            }
        }

        private void DrawSmallArrowButton(Graphics g, Rectangle r, bool up)
        {
            using (var b = new SolidBrush(Color.FromArgb(160, 160, 160)))
                g.FillRectangle(b, r);
            using (var p = new Pen(Color.FromArgb(70, 70, 70)))
                g.DrawRectangle(p, r.Left, r.Top, r.Width - 1, r.Height - 1);
            float cx = r.Left + r.Width / 2f;
            float cy = r.Top + r.Height / 2f;
            using (var b = new SolidBrush(Color.FromArgb(40, 40, 40)))
            {
                if (up)
                    g.FillPolygon(b, new[]
                    {
                        new PointF(cx, cy - Px(4)),
                        new PointF(cx - Px(3), cy + Px(2)),
                        new PointF(cx + Px(3), cy + Px(2))
                    });
                else
                    g.FillPolygon(b, new[]
                    {
                        new PointF(cx, cy + Px(4)),
                        new PointF(cx - Px(3), cy - Px(2)),
                        new PointF(cx + Px(3), cy - Px(2))
                    });
            }
        }

        private void DrawEyedropper(Graphics g, Rectangle r)
        {
            using (var p = new Pen(Color.FromArgb(64, 64, 64), 1.2f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawLine(p, r.Left + Px(4), r.Bottom - Px(2), r.Right - Px(4), r.Top + Px(2));
                g.DrawEllipse(p, r.Right - Px(7), r.Top + Px(1), Px(4), Px(4));
            }
        }

        private void DrawFoldout(Graphics g, Rectangle r, bool open)
        {
            int cx = r.Left + r.Width / 2;
            int cy = r.Top + r.Height / 2;
            using (var b = new SolidBrush(Color.FromArgb(160, 160, 160)))
            {
                if (open)
                    g.FillPolygon(b, new[]
                    {
                        new Point(cx - Px(4), cy - Px(2)),
                        new Point(cx + Px(4), cy - Px(2)),
                        new Point(cx, cy + Px(3))
                    });
                else
                    g.FillPolygon(b, new[]
                    {
                        new Point(cx - Px(2), cy - Px(4)),
                        new Point(cx - Px(2), cy + Px(4)),
                        new Point(cx + Px(3), cy)
                    });
            }
        }

        private void DrawDropdown(Graphics g, Row r, bool hot)
        {
            bool open = _openDrop == r;
            using (var b = new SolidBrush(FieldBg))
                g.FillRectangle(b, r.Field);
            using (var p = new Pen((open || hot) ? HoverBorder : FieldBorder))
                g.DrawRectangle(p, r.Field.Left, r.Field.Top, r.Field.Width - 1, r.Field.Height - 1);
            TextRenderer.DrawText(g, r.Value, _font,
                new Rectangle(r.Field.Left + Px(6), r.Field.Top, r.Field.Width - Px(28), r.Field.Height),
                FieldText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

            float cx = r.Field.Right - Px(11);
            float cy = r.Field.Top + r.Field.Height / 2f;
            using (var b = new SolidBrush(Color.FromArgb(168, 168, 168)))
                g.FillPolygon(b, new[]
                {
                    new PointF(cx - Px(4), cy - Px(2)),
                    new PointF(cx + Px(4), cy - Px(2)),
                    new PointF(cx, cy + Px(3))
                });
        }

        private void DrawCheckbox(Graphics g, Rectangle box, bool on, bool hot)
        {
            using (var b = new SolidBrush(FieldBg))
                g.FillRectangle(b, box);
            using (var p = new Pen(hot ? HoverBorder : (on ? FieldBorder : Color.FromArgb(102, 102, 102))))
                g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
            if (on)
            {
                using (var p = new Pen(Color.FromArgb(225, 225, 225), Math.Max(1.4f, Px(1))))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    g.DrawLine(p, box.Left + Px(3), box.Top + box.Height * 0.55f,
                                  box.Left + box.Width * 0.42f, box.Bottom - Px(3));
                    g.DrawLine(p, box.Left + box.Width * 0.42f, box.Bottom - Px(3),
                                  box.Right - Px(3), box.Top + Px(3));
                }
            }
        }

        private void PaintPopup(Graphics g)
        {
            using (var b = new SolidBrush(PopupBg))
                g.FillRectangle(b, _popupRect);
            using (var p = new Pen(PopupBorder))
                g.DrawRectangle(p, _popupRect.Left, _popupRect.Top, _popupRect.Width - 1, _popupRect.Height - 1);

            int itemH = Px(19);
            for (int i = 0; i < _openDrop.Options.Length; i++)
            {
                var item = new Rectangle(_popupRect.Left + Px(1), _popupRect.Top + Px(3) + i * itemH,
                    _popupRect.Width - Px(2), itemH);
                bool sel = _openDrop.Options[i] == _openDrop.Value;
                if (sel || _popupHover == i)
                {
                    using (var b = new SolidBrush(sel ? PopupCheck : PopupHoverBg))
                        g.FillRectangle(b, item);
                }
                if (sel)
                {
                    using (var p = new Pen(Color.White, Math.Max(1.4f, Px(1))))
                    {
                        p.StartCap = LineCap.Round;
                        p.EndCap = LineCap.Round;
                        g.DrawLine(p, item.Left + Px(6), item.Top + itemH * 0.55f,
                                      item.Left + Px(9), item.Bottom - Px(5));
                        g.DrawLine(p, item.Left + Px(9), item.Bottom - Px(5),
                                      item.Left + Px(15), item.Top + Px(5));
                    }
                }
                Color tc = sel ? Color.White : PopupText;
                float tx = item.Left + Px(22);
                TextRenderer.DrawText(g, _openDrop.Options[i], _font,
                    new Rectangle((int)tx, item.Top, (int)(item.Right - tx), itemH),
                    tc, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        private bool GetCheck(Row r)
        {
            bool val;
            return _checks.TryGetValue(r.Key, out val) && val;
        }

        // ==================== 交互 ====================

        private string HitTest(Point p)
        {
            if (_rClose.Contains(p)) return "close";
            if (_rTitle.Contains(p)) return "title";

            if (_openDrop != null && !_popupRect.IsEmpty)
            {
                int itemH = Px(19);
                for (int i = 0; i < _openDrop.Options.Length; i++)
                {
                    var item = new Rectangle(_popupRect.Left, _popupRect.Top + Px(3) + i * itemH,
                        _popupRect.Width, itemH);
                    if (item.Contains(p)) return "pop:" + i;
                }
                if (_popupRect.Contains(p)) return "pop:-1";
                if (_openDrop.Field.Contains(p)) return "ctl:" + _rows.IndexOf(_openDrop);
            }

            for (int i = 0; i < _catRects.Length; i++)
                if (_catRects[i].Contains(p)) return "cat:" + i;

            if (p.Y < RowsTop || p.Y >= _rPage.Bottom || p.X < _rPage.Left || p.X >= _rPage.Right)
                return null;

            for (int i = 0; i < _rows.Count; i++)
            {
                Row r = _rows[i];
                if (r.Field.IsEmpty || !r.Field.Contains(p)) continue;
                if (r.Kind == "check" || r.Kind == "drop" || r.Kind == "text" ||
                    r.Kind == "slider" ||
                    r.Kind == "color" || r.Kind == "button" ||
                    r.Kind == "widebutton" || r.Kind == "regen")
                    return "ctl:" + i;
            }
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (_dragSlider != null && e.Button == MouseButtons.Left)
            {
                UpdateSlider(_dragSlider, e.X);
                Invalidate();
                return;
            }

            string hit = HitTest(e.Location);
            bool hand = hit != null && (hit.StartsWith("ctl:") || hit.StartsWith("pop:") ||
                                        hit.StartsWith("cat:") || hit == "close");
            Cursor = hand ? Cursors.Hand : Cursors.Default;

            int hover = -1;
            if (_openDrop != null && hit != null && hit.StartsWith("pop:"))
                int.TryParse(hit.Substring(4), out hover);

            if (hit != _hot || hover != _popupHover)
            {
                _hot = hit;
                _popupHover = hover;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            string hit = HitTest(e.Location);

            if (hit == "title")
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
                return;
            }
            if (hit == "close")
            {
                Close();
                return;
            }

            if (hit != null && hit.StartsWith("pop:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(hit.Substring(4), out idx) && idx >= 0)
                    ApplyOption(_openDrop, _openDrop.Options[idx]);
                else
                {
                    _openDrop = null;
                    Invalidate();
                }
                return;
            }

            if (hit != null && hit.StartsWith("cat:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(hit.Substring(4), out idx) && idx >= 0 && idx < _cats.Count)
                {
                    CatItem it = _cats[idx];
                    if (it.IsGroup)
                    {
                        if (it.Name == "2D") _open2D = !_open2D;
                        else if (it.Name == "Analysis") _openAnalysis = !_openAnalysis;
                        RecalcLayout();
                        Invalidate();
                    }
                    else
                    {
                        SetCategory(it.Name);
                    }
                }
                return;
            }

            if (_openDrop != null)
            {
                _openDrop = null;
                Invalidate();
            }

            if (hit != null && hit.StartsWith("ctl:", StringComparison.Ordinal))
            {
                int idx;
                if (!int.TryParse(hit.Substring(4), out idx) || idx < 0 || idx >= _rows.Count) return;
                Row r = _rows[idx];
                if (r.Kind == "check")
                {
                    _checks[r.Key] = !GetCheck(r);
                    Invalidate();
                }
                else if (r.Kind == "drop")
                {
                    _openDrop = r;
                    OpenPopup(r);
                    Invalidate();
                }
                else if (r.Kind == "text")
                {
                    if (_editRow != r) { _editRow = r; _editText = r.Value; _editFresh = true; }
                    Invalidate();
                }
                else if (r.Kind == "slider")
                {
                    _dragSlider = r;
                    UpdateSlider(r, e.X);
                    Invalidate();
                }
            }
            else
            {
                if (_editRow != null) CommitEdit();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragSlider != null)
            {
                _dragSlider = null;
                Invalidate();
            }
        }

        private void UpdateSlider(Row r, int mouseX)
        {
            if (r.Track.Width <= 0) return;
            float ratio = (float)(mouseX - r.Track.Left) / r.Track.Width;
            ratio = Math.Max(0f, Math.Min(1f, ratio));
            r.Ratio = ratio;
            double v = ratio * r.Max;
            if (r.Max >= 5)
                r.Value = Math.Round(v).ToString(CultureInfo.InvariantCulture);
            else
                r.Value = Math.Round(v, 1).ToString("0.0#", CultureInfo.InvariantCulture);
            _texts[r.Key] = r.Value;
        }

        private void OpenPopup(Row r)
        {
            int maxW = 0;
            foreach (string o in r.Options)
                maxW = Math.Max(maxW, TextRenderer.MeasureText(o, _font, new Size(10000, 100),
                    TextFormatFlags.NoPadding).Width);
            int w = maxW + Px(34);
            int h = r.Options.Length * Px(19) + Px(6);
            int x = r.Field.Left;
            int y = r.Field.Bottom + Px(1);
            if (y + h > ClientSize.Height - Px(4)) y = r.Field.Top - h - Px(1);
            if (x + w > ClientSize.Width - Px(4)) x = ClientSize.Width - Px(4) - w;
            _popupRect = new Rectangle(x, y, w, h);
            _popupHover = -1;
        }

        private void ApplyOption(Row r, string option)
        {
            if (r == null) return;
            r.Value = option;
            _texts[r.Key] = option;
            _openDrop = null;
            Invalidate();
        }

        private void CommitEdit()
        {
            if (_editRow == null) return;
            _texts[_editRow.Key] = _editText;
            _editRow.Value = _editText;
            _editRow = null;
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                if (_openDrop != null) { _openDrop = null; }
                else if (_editRow != null) { _editRow = null; }
                else { Close(); }
                Invalidate();
                e.Handled = true;
                return;
            }
            if (_editRow != null)
            {
                if (e.KeyCode == Keys.Back)
                {
                    if (_editText.Length > 0) _editText = _editText.Substring(0, _editText.Length - 1);
                    _editFresh = false;
                    Invalidate();
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Enter)
                {
                    CommitEdit();
                    e.Handled = true;
                }
            }
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (_editRow == null) return;
            char c = e.KeyChar;
            if (!char.IsControl(c))
            {
                if (_editFresh) { _editText = ""; _editFresh = false; }
                if (char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_' || c == ' ')
                    _editText += c;
                Invalidate();
            }
            e.Handled = true;
        }
    }
}
