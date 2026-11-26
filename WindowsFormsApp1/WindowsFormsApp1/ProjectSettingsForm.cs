using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    /// <summary>
    /// Project Settings 窗口（深色，左侧分类列表 + 右侧设置页，对齐参考截图）。
    /// 已完整实现：Adaptive Performance、Audio、Burst AOT Settings、Editor。
    /// </summary>
    internal sealed class ProjectSettingsForm : Form
    {
        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HTCAPTION = 0x2;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private static readonly Color Bg = Color.FromArgb(56, 56, 56);
        private static readonly Color HeaderBg = Color.FromArgb(60, 60, 60);
        private static readonly Color TitleBg = Color.FromArgb(48, 48, 48);
        private static readonly Color SideBg = Color.FromArgb(52, 52, 52);
        private static readonly Color TextColor = Color.FromArgb(214, 214, 214);
        private static readonly Color LabelColor = Color.FromArgb(190, 190, 190);
        private static readonly Color SectionColor = Color.FromArgb(228, 228, 228);
        private static readonly Color DimText = Color.FromArgb(150, 150, 150);
        private static readonly Color FieldBg = Color.FromArgb(33, 33, 33);
        private static readonly Color FieldBorder = Color.FromArgb(65, 65, 65);
        private static readonly Color FieldText = Color.FromArgb(205, 205, 205);
        private static readonly Color Accent = Color.FromArgb(62, 110, 158);
        private static readonly Color HoverBorder = Color.FromArgb(76, 138, 200);
        private static readonly Color LinkBlue = Color.FromArgb(96, 160, 220);
        private static readonly Color PopupBg = Color.FromArgb(222, 222, 222);
        private static readonly Color PopupBorder = Color.FromArgb(92, 92, 92);
        private static readonly Color PopupHoverBg = Color.FromArgb(243, 243, 243);
        private static readonly Color PopupText = Color.FromArgb(48, 48, 48);
        private static readonly Color PopupCheck = Color.FromArgb(46, 116, 196);

        private static readonly string[] Categories =
        {
            "Adaptive Performance", "Audio", "Burst AOT Settings", "Editor", "Graphics",
            "Input Manager", "Memory Settings", "Package Manager", "Physics", "Physics 2D",
            "Player", "Preset Manager", "Quality", "Scene Template", "Script Execution Order",
            "Services", "Tags and Layers", "TextMesh Pro", "Texture Manager Settings",
            "Thread Settings", "Time",
            "Timeline", "UI Builder", "Version Control", "Unity Version Control Settings",
            "Visual Scripting", "XR Plug-in Management"
        };

        private readonly Font _font = new Font("Segoe UI", 8.5f);
        private readonly Font _fontBold = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        private readonly Font _fontTitle = new Font("Segoe UI", 9.5f);
        private readonly Font _fontPage = new Font("Segoe UI", 11f, FontStyle.Bold);

        private Rectangle _rTitle, _rClose, _rSide, _rPage;
        private Rectangle[] _catRects = new Rectangle[0];
        private Rectangle _rReadMore, _rInstall;
        private int _selected;
        private string _hot;
        private bool _vcOpen = true;

        private readonly List<Row> _rows = new List<Row>();
        private readonly Dictionary<string, string> _texts = new Dictionary<string, string>();
        private readonly Dictionary<string, bool> _checks = new Dictionary<string, bool>();
        private readonly Dictionary<string, float> _sliders = new Dictionary<string, float>();
        private readonly Dictionary<string, HashSet<string>> _multis = new Dictionary<string, HashSet<string>>();
        private int _contentHeight;
        private int _scroll;
        private Row _openDrop;
        private Rectangle _popupRect;
        private int _popupHover = -1;
        private Row _editRow;
        private string _editText = "";
        private bool _editFresh;
        private bool _dragSlider;
        private int _memTab;
        private Rectangle[] _memTabRects = new Rectangle[2];
        private int _p2dTab;
        private Rectangle[] _p2dTabRects = new Rectangle[2];
        private int _playerPlat;
        private Rectangle[] _platRects = new Rectangle[3];

        /// <summary>设置行</summary>
        private sealed class Row
        {
            public string Kind;     // section / sublabel / note / footnote / row
            public string Control;  // text / dropdown / check / slider / object
            public string Key;
            public string Label;
            public string Value;
            public string[] Options;
            public string Link;
            public bool Multi;
            public int Indent;
            public bool Arrow;
            public bool Dim;
            public float Max;
            public int FieldW;      // 字段固定宽度（0 表示铺满右侧）
            public string Trail;    // 字段右侧附加的小数值框
            public Rectangle Rect;
            public Rectangle Field;
            public Rectangle LinkRect;
        }

        public ProjectSettingsForm(string initialCategory)
        {
            _selected = 0;
            if (!string.IsNullOrEmpty(initialCategory))
            {
                int idx = Array.IndexOf(Categories, initialCategory);
                if (idx >= 0) _selected = idx;
            }

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Project Settings";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            ClientSize = new Size(Px(920), Px(600));
            BuildPage();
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

        private void RecalcLayout()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            _rTitle = new Rectangle(0, 0, w, Px(28));
            _rClose = new Rectangle(w - Px(32), 0, Px(32), Px(28));
            _rSide = new Rectangle(0, _rTitle.Bottom, Px(270), h - _rTitle.Bottom);
            _rPage = new Rectangle(_rSide.Right, _rTitle.Bottom, w - _rSide.Right, h - _rTitle.Bottom);

            _catRects = new Rectangle[Categories.Length];
            int y = _rSide.Top + Px(8);
            for (int i = 0; i < Categories.Length; i++)
            {
                bool hidden = Categories[i] == "Unity Version Control Settings" && !_vcOpen;
                if (hidden)
                {
                    _catRects[i] = Rectangle.Empty;
                    continue;
                }
                _catRects[i] = new Rectangle(_rSide.Left, y, _rSide.Width, Px(20));
                y += Px(20);
            }

            _rReadMore = new Rectangle(_rPage.Left + Px(16), _rPage.Top + Px(128), Px(70), Px(18));
            _rInstall = new Rectangle(_rPage.Left + Px(16), _rPage.Top + Px(160), _rPage.Width - Px(32), Px(28));
        }

        private string CurrentCategory { get { return Categories[_selected]; } }

        private bool IsBurst { get { return CurrentCategory == "Burst AOT Settings"; } }

        private bool IsMemory { get { return CurrentCategory == "Memory Settings"; } }

        private bool IsPhysics2D { get { return CurrentCategory == "Physics 2D"; } }

        private int RowsTop
        {
            get { return _rPage.Top + ((IsBurst || IsMemory || IsPhysics2D) ? Px(68) : Px(46)); }
        }

        // ==================== 页面构建 ====================

        private void SetCategory(int idx)
        {
            if (idx < 0 || idx >= Categories.Length || idx == _selected) return;
            _selected = idx;
            _scroll = 0;
            _openDrop = null;
            _editRow = null;
            _dragSlider = false;
            BuildPage();
            Invalidate();
        }

        private void BuildPage()
        {
            _rows.Clear();
            _scroll = 0;
            _openDrop = null;
            _editRow = null;

            switch (CurrentCategory)
            {
                case "Audio": BuildAudioPage(); break;
                case "Burst AOT Settings": BuildBurstPage(); break;
                case "Editor": BuildEditorPage(); break;
                case "Preset Manager": BuildPresetManagerPage(); break;
                case "Quality": BuildQualityPage(); break;
                case "Scene Template": BuildSceneTemplatePage(); break;
                case "Script Execution Order": BuildScriptOrderPage(); break;
                case "Graphics": BuildGraphicsPage(); break;
                case "Input Manager": BuildInputManagerPage(); break;
                case "Memory Settings": BuildMemoryPage(); break;
                case "Package Manager": BuildPackageManagerPage(); break;
                case "Physics": BuildPhysicsPage(); break;
                case "Physics 2D": BuildPhysics2DPage(); break;
                case "Player": BuildPlayerPage(); break;
                case "Services": BuildServicesPage(); break;
                case "Tags and Layers": BuildTagsLayersPage(); break;
                case "TextMesh Pro": BuildTextMeshProPage(); break;
                case "Time": BuildTimePage(); break;
                case "Timeline": BuildTimelinePage(); break;
                case "UI Builder": BuildUiBuilderPage(); break;
                case "Version Control": BuildVersionControlPage(); break;
                case "Unity Version Control Settings": BuildUnityVcsPage(); break;
                case "Visual Scripting": BuildVisualScriptingPage(); break;
                case "XR Plug-in Management": BuildXrPluginsPage(); break;
            }

            int total = 0;
            for (int i = 0; i < _rows.Count; i++) total += RowHeight(_rows[i]);
            _contentHeight = total;
        }

        private int RowHeight(Row r)
        {
            switch (r.Kind)
            {
                case "section": return Px(26);
                case "note": return Px(24);
                case "note2": return Px(34);
                case "iconbar": return Px(30);
                case "warn": return Px(24);
                case "noteactions": return Px(24);
                case "grouph": return Px(22);
                case "registry": return Px(172);
                case "matrix": return Px(224);
                case "matrixbuttons": return Px(28);
                case "iconpanel": return Px(158);
                case "emptylist": return Px(30);
                case "logtable": return Px(150);
                case "templates": return Px(112);
                case "presetbtn": return Px(48);
                case "qlevels": return Px(176);
                case "qadd": return Px(30);
                case "cascade": return Px(24);
                case "typerow": return Px(19);
                case "addtype": return Px(28);
                case "revertbtn": return Px(30);
                case "soheader": return Px(20);
                case "sospacer": return Px(20);
                case "sorow": return Px(18);
                case "soplus": return Px(22);
                case "sobuttons": return Px(30);
                case "footnote": return Px(26);
                case "shead": return Px(27);
                case "divider": return Px(13);
                case "infolabel": return Px(32);
                case "label": return Px(30);
                case "sbtn": return Px(30);
                case "linkline": return Px(23);
                case "para": return Px(24);
                case "para3": return Px(52);
                case "importbtn": return Px(30);
                case "leftcheck": return Px(22);
                case "notebox": return Px(50);
                case "noteboxbig": return Px(68);
                case "stacked": return Px(44);
                case "tagsect": return Px(21);
                case "tagbox": return Px(27);
                case "tagsort": return Px(26);
                case "layerrow": return Px(18);
                case "labelbtn": return Px(28);
                default: return Px(19);
            }
        }

        private string NextKey(string label) { return CurrentCategory + "#" + _rows.Count + "#" + label; }

        private void AddSection(string label, string link = null)
        {
            _rows.Add(new Row { Kind = "section", Label = label, Link = link });
        }

        private void AddSubLabel(string label)
        {
            _rows.Add(new Row { Kind = "sublabel", Label = label });
        }

        private void AddDimLabel(string label, int indent)
        {
            _rows.Add(new Row { Kind = "dimlabel", Label = label, Indent = indent });
        }

        private void AddNote(string text)
        {
            _rows.Add(new Row { Kind = "note", Label = text });
        }

        private void AddFootnote(string text)
        {
            _rows.Add(new Row { Kind = "footnote", Label = text });
        }

        private void AddText(string label, string initial, string link = null, int indent = 0, int fieldW = 0)
        {
            string key = NextKey(label);
            string val;
            if (!_texts.TryGetValue(key, out val)) { val = initial; _texts[key] = val; }
            _rows.Add(new Row
            {
                Kind = "row", Control = "text", Label = label, Key = key, Value = val,
                Link = link, Indent = indent, FieldW = fieldW
            });
        }

        private void AddDropdown(string label, string[] options, string initial, bool multi = false, string link = null, int indent = 0)
        {
            string key = NextKey(label);
            string val;
            if (!_texts.TryGetValue(key, out val)) { val = initial; _texts[key] = val; }
            var row = new Row
            {
                Kind = "row", Control = "dropdown", Label = label, Key = key,
                Value = val, Options = options, Multi = multi, Link = link, Indent = indent
            };
            if (multi)
            {
                HashSet<string> set;
                if (!_multis.TryGetValue(key, out set))
                {
                    set = new HashSet<string>();
                    if (options != null)
                        foreach (string o in options)
                            if (val != null && val.Contains(o)) set.Add(o);
                    _multis[key] = set;
                }
                row.Value = BuildMultiValue(row);
            }
            _rows.Add(row);
        }

        private string BuildMultiValue(Row r)
        {
            HashSet<string> set;
            if (!_multis.TryGetValue(r.Key, out set) || set.Count == 0) return "Nothing";
            var parts = new List<string>();
            foreach (string o in r.Options)
                if (set.Contains(o)) parts.Add(o);
            return string.Join(", ", parts.ToArray());
        }

        private void AddCheck(string label, bool initial, string link = null, int indent = 0,
            bool arrow = false, bool dim = false)
        {
            string key = NextKey(label);
            bool val;
            if (!_checks.TryGetValue(key, out val)) { val = initial; _checks[key] = val; }
            _rows.Add(new Row
            {
                Kind = "row", Control = "check", Label = label, Key = key, Link = link,
                Indent = indent, Arrow = arrow, Dim = dim
            });
        }

        private void AddDimCheck(string label, int indent, bool initial)
        {
            AddCheck(label, initial, null, indent, false, true);
        }

        private void AddWarnNote(string text)
        {
            _rows.Add(new Row { Kind = "warn", Label = text });
        }

        private void AddNoteActions(string text)
        {
            _rows.Add(new Row { Kind = "noteactions", Label = text });
        }

        private void AddSlider(string label, float initial, float max = 100f, int indent = 0)
        {
            string key = NextKey(label);
            float val;
            if (!_sliders.TryGetValue(key, out val)) { val = initial; _sliders[key] = val; }
            _rows.Add(new Row
            {
                Kind = "row", Control = "slider", Label = label, Key = key,
                Value = ((int)val).ToString(), Max = max, Indent = indent
            });
        }

        private void AddObjectField(string label, string value = null, int indent = 0)
        {
            _rows.Add(new Row
            {
                Kind = "row", Control = "object", Label = label, Key = NextKey(label), Value = value,
                Indent = indent
            });
        }

        private void AddColorRow(string label, Color color, int indent = 0)
        {
            _rows.Add(new Row
            {
                Kind = "row", Control = "color", Label = label, Key = NextKey(label),
                Indent = indent, Value = color.ToArgb().ToString()
            });
        }

        private void AddIconPanel()
        {
            _rows.Add(new Row { Kind = "iconpanel" });
        }

        private void AddEmptyList(string links = null)
        {
            _rows.Add(new Row { Kind = "emptylist", Link = links });
        }

        private void AddFullObjectField(string value)
        {
            _rows.Add(new Row { Kind = "row", Control = "objectfull", Key = NextKey("asset"), Value = value });
        }

        private void AddAxisField(string label)
        {
            _rows.Add(new Row { Kind = "row", Control = "axis", Label = label, Key = NextKey(label) });
        }

        private void AddNote2(string line1, string line2)
        {
            _rows.Add(new Row { Kind = "note2", Label = line1 + "|" + line2 });
        }

        private void AddIconBar()
        {
            _rows.Add(new Row { Kind = "iconbar", Label = "" });
        }

        private void BuildAudioPage()
        {
            AddText("Global Volume", "1");
            AddText("Volume Rolloff Scale", "1");
            AddText("Doppler Factor", "1");
            AddDropdown("Default Speaker Mode",
                new[] { "Mono", "Stereo", "Quad", "Surround 5.1", "Surround 7.1", "ProLogic DTS" }, "Stereo");
            AddText("System Sample Rate", "0");
            AddDropdown("DSP Buffer Size",
                new[] { "Default", "Best latency", "Good latency", "Best performance" }, "Default");
            AddNote("The requested buffer size (default) has been overridden to 1024 by the operating system");
            AddText("Max Virtual Voices", "512");
            AddText("Max Real Voices", "32");
            AddDropdown("Spatializer Plugin", new[] { "None" }, "None");
            AddDropdown("Ambisonic Decoder Plugin", new[] { "None" }, "None");
            AddCheck("Disable Tuanjie Audio", false);
            AddCheck("Enable Output Suspension (editor only)", true);
            AddCheck("Visualize Effects", true);
        }

        private void BuildBurstPage()
        {
            AddDropdown("Target Platform", new[] { "Windows" }, "Windows");
            AddCheck("Enable Burst Compilation", true);
            AddCheck("Enable Optimizations", true);
            AddCheck("Force Debug Information", false);
            AddDropdown("Debug Information Kind", new[] { "Line Only", "Full" }, "Full");
            AddDropdown("Target 64BIT CPU Architectures",
                new[] { "Nothing", "Everything", "SSE2", "SSE4", "AVX", "AVX2" }, "SSE2, AVX2", true);
            AddDropdown("Optimize For",
                new[] { "Default", "Performance", "Size", "Fast Compilation", "Balanced" }, "Default");
            AddDropdown("Floating Point Mode",
                new[] { "Default", "Strict", "Deterministic", "Fast" }, "Default");
            AddText("Disabled Warnings*", "");
            AddFootnote("* Shared setting common across all platforms");
        }

        private void BuildEditorPage()
        {
            AddSection("Tuanjie Remote");
            AddDropdown("Device", new[] { "None", "Any Android Device" }, "None");
            AddDropdown("Compression", new[] { "JPEG", "PNG" }, "JPEG");
            AddDropdown("Resolution", new[] { "Downsize", "Normal" }, "Downsize");
            AddDropdown("Joystick Source", new[] { "Remote", "Local" }, "Remote");

            AddSection("Asset Serialization");
            AddDropdown("Mode", new[] { "Mixed", "Force Binary", "Force Text" }, "Force Text");
            AddCheck("Serialize Inline Mappings On One Line", true);

            AddSection("Default Behaviour Mode");
            AddDropdown("Mode", new[] { "3D", "2D" }, "2D");

            AddSection("Asset Pipeline");
            AddCheck("Remove unused Artifacts on Restart", true);
            AddCheck("Remove Unused References From Material", false);
            AddCheck("Parallel Import", false, "Learn more…");
            AddText("Desired Import Worker Count", "7");
            AddText("Standby Import Worker Count", "2");
            AddText("Idle Import Worker Shutdown Delay", "60");
            AddCheck("Enable Storage Artifact References In DB", false);
            AddCheck("Deterministic Texture Compression", false);
            AddCheck("Narrowing Artifact Dependencies", false);

            AddSection("Multi-process AssetBundle Building", "Learn more…");
            AddText("Desired Build Worker Count", "2");

            AddSection("Cache Server (project specific)", "Learn more…");
            AddDropdown("Mode",
                new[] { "Use global settings (stored in preferences)", "Disabled" },
                "Use global settings (stored in preferences)");

            AddSection("Prefab Mode");
            AddCheck("Allow Auto Save", true);
            AddSubLabel("Editing Environments");
            AddObjectField("Regular Environment");
            AddObjectField("UI Environment");

            AddSection("Graphics");
            AddCheck("Show Lightmap Resolution Overlay", true);
            AddCheck("Use legacy Light Probe sample counts", false);
            AddCheck("Enable baked cookies support", false);
            AddCheck("Enable Enlighten for Baked GI (Legacy)", false);

            AddSection("Sprite Packer");
            AddSlider("Max SpriteAtlas Cache Size (GB)", 10f);
            AddDropdown("Mode",
                new[]
                {
                    "Disabled", "Sprite Atlas V1 - Enabled For Builds", "Sprite Atlas V1 - Always Enabled",
                    "Sprite Atlas V2 - Enabled", "Sprite Atlas V2 - Enabled for Builds"
                },
                "Sprite Atlas V2 - Enabled");

            AddSection("C# Project Generation");
            AddText("Additional extensions to include", "txt;xml;fnt;cd;asmdef;asmref;rsp");
            AddText("Root namespace", "");

            AddSection("Texture Compressors");
            AddDropdown("BC7 Compressor", new[] { "Default", "ISPC (legacy)", "bc7e" }, "Default");
            AddDropdown("ETC Compressor", new[] { "Legacy", "Default", "Custom" }, "Default");
            AddDropdown("Fast", new[] { "etcpak" }, "etcpak", false, null, 10);
            AddDropdown("Normal", new[] { "ETCPACK Fast" }, "ETCPACK Fast", false, null, 10);
            AddDropdown("Best", new[] { "Etc2Comp Best" }, "Etc2Comp Best", false, null, 10);

            AddSection("Line Endings For New Scripts");
            AddDropdown("Mode", new[] { "OS Native", "Unix", "Windows" }, "OS Native");

            AddSection("Streaming Settings");
            AddCheck("Enable Texture Streaming in Play Mode", true);
            AddCheck("Enable Texture Streaming in Edit Mode", true);
            AddCheck("Load texture data on demand", false);

            AddSection("Shader Compilation");
            AddCheck("Asynchronous Shader Compilation", true);

            AddSection("Enter Play Mode Settings");
            AddCheck("Enter Play Mode Options", false);
            AddDimLabel("Reload Domain", 10);
            AddDimLabel("Reload Scene", 10);

            AddSection("Numbering Scheme");
            AddDropdown("Game Object Naming", new[] { "Prefab (1)", "Prefab-1", "Prefab_1" }, "Prefab (1)");
            AddText("Game Object Digits", "1");
            AddNote2("Instances of prefab 'Clap' will become 'Clap (1)'",
                "Instances of prefab 'High5' will become 'High5 (1)'");
            AddCheck("Space Before Number In Asset Names", false);

            AddSection("Inspector");
            AddCheck("Use IMGUI Default Inspector", false);

            AddSection("Script Encryption (Experimental)");
            AddCheck("Enable Script Encryption", false);

            AddSection("Instant Player (Experimental)");
            AddCheck("Caching Runtime NativeAsset", false);
            AddCheck("Instant Assets", false);
        }

        private void BuildGraphicsPage()
        {
            AddSection("Scriptable Render Pipeline Settings");
            AddFullObjectField("None (Render Pipeline Asset)");

            AddSection("Camera Settings");
            AddDropdown("Transparency Sort Mode",
                new[] { "Default", "Perspective", "Orthographic", "Custom Axis" }, "Default");
            AddAxisField("Transparency Sort Axis");

            AddSection("Tier Settings", "Open Editor...");
            AddIconBar();
            AddTier("Low (Tier 1)", "Low");
            AddTier("Medium (Tier 2)", "Low");
            AddTier("High (Tier 3)", "Medium");

            AddSection("Built-in Shader Settings");
            string[] shaderOpts = { "No Support", "Built-in shader", "Custom shader" };
            AddDropdown("Deferred", shaderOpts, "Built-in shader");
            AddDropdown("Deferred Reflections", shaderOpts, "Built-in shader");
            AddDropdown("Screen Space Shadows", shaderOpts, "Built-in shader");
            AddDropdown("Depth Normals", shaderOpts, "Built-in shader");
            AddDropdown("Motion Vectors", shaderOpts, "Built-in shader");
            AddDropdown("Light Halo", shaderOpts, "Built-in shader");
            AddDropdown("Lens Flare", shaderOpts, "Built-in shader");
            AddDropdown("Video",
                new[] { "Don't Include", "Include if referenced", "Always include" }, "Always include");

            AddSection("Always Included Shaders");
            AddText("Size", "7");
            AddObjectField("Element 0", "Legacy Shaders/Diffuse");
            AddObjectField("Element 1", "Hidden/CubeBlur");
            AddObjectField("Element 2", "Hidden/CubeCopy");
            AddObjectField("Element 3", "Hidden/CubeBlend");
            AddObjectField("Element 4", "Sprites/Default");
            AddObjectField("Element 5", "UI/Default");
            AddObjectField("Element 6", "UI/DefaultETC1");

            AddSection("Shader Stripping");
            AddDropdown("Lightmap Modes", new[] { "Automatic", "Custom" }, "Automatic");
            AddDropdown("Fog Modes", new[] { "Automatic", "Custom" }, "Automatic");
            AddDropdown("Instancing Variants",
                new[] { "Strip Unused", "Strip All", "Keep All" }, "Strip Unused");
            AddDropdown("BatchRendererGroup Variants",
                new[] { "Strip if No Hybrid Renderer package", "Strip All", "Keep All" },
                "Strip if No Hybrid Renderer package");

            AddSection("Shader Loading");
            AddCheck("Log Shader Compilation", false);
            AddDropdown("Renderer Light Probe Selection",
                new[] { "Find closest Light Probe", "Use Ambient Probe" }, "Find closest Light Probe");
            AddSubLabel("Preloaded Shaders");
            AddText("Size", "0");
            AddCheck("Preload shaders after showing first scene", false);
            AddNoteActions("Currently tracked: 12 shaders 12 total variants");

            AddSection("Model Importing");
            AddObjectField("Model Import Default Material", "None (Material)");

            AddSection("Culling Settings");
            AddCheck("Camera-Relative Culling", true);
            AddDimCheck("Lights", 10, true);
            AddDimCheck("Shadows", 10, true);

            AddSection("MiniGame Exclusive Settings");
            AddCheck("Dynamic Buffer Reuse", false);
            AddCheck("Disable Clear Alpha", false);

            AddSection("Shading Settings");
            AddWarnNote("This feature is experimental and will be officially released in a later version.");
            AddDropdown("Variable Rate Shading Mode",
                new[] { "Off", "Custom Shading", "Camera-Relative Shading" }, "Off");
        }

        private void AddTier(string title, string giUsage)
        {
            AddSection(title, "Use Defaults");
            AddDropdown("Standard Shader Quality", new[] { "Low", "Medium", "High" }, "High");
            AddCheck("Reflection Probes Box Projection", true, null, 0, true);
            AddCheck("Reflection Probes Blending", true, null, 0, true);
            AddCheck("Detail Normal Map", true, null, 0, true);
            AddCheck("Enable Semitransparent Shadows", true, null, 0, true);
            AddCheck("Enable Light Probe Proxy Volume", true, null, 0, true);
            AddCheck("Cascaded Shadows", true, null, 0, true);
            AddCheck("Prefer 32-bit shadow maps", false, null, 0, true);
            AddCheck("Use HDR", false, null, 0, true);
            AddDropdown("HDR Mode", new[] { "Off", "FP16", "R11G11B10" }, "FP16");
            AddDropdown("Rendering Path", new[] { "Forward", "Deferred", "Vertex Lit" }, "Forward");
            AddDropdown("Realtime Global Illumination CPU Usage",
                new[] { "Low", "Medium", "High" }, giUsage);
        }

        private void AddGroupHeader(string label, int indent)
        {
            _rows.Add(new Row { Kind = "grouph", Label = label, Indent = indent });
        }

        private void AddNoteLink(string text, string link)
        {
            _rows.Add(new Row { Kind = "note", Label = text, Link = link });
        }

        private void AddVector3(string label, string x, string y, string z)
        {
            _rows.Add(new Row
            {
                Kind = "row", Control = "vec3", Label = label, Key = NextKey(label),
                Value = x + "|" + y + "|" + z
            });
        }

        private void AddVector2(string label, string x, string y)
        {
            _rows.Add(new Row
            {
                Kind = "row", Control = "vec2", Label = label, Key = NextKey(label),
                Value = x + "|" + y
            });
        }

        private void AddUnitValue(string label, string value, string unit, int indent = 0)
        {
            _rows.Add(new Row
            {
                Kind = "row", Control = "unitval", Label = label, Key = NextKey(label),
                Value = value, Link = unit, Indent = indent
            });
        }

        private void AddRegistryPanel()
        {
            _rows.Add(new Row { Kind = "registry" });
        }

        private void AddMatrix(int layerCount, bool allChecked)
        {
            _rows.Add(new Row { Kind = "matrix", Value = layerCount + "|" + (allChecked ? "1" : "0") });
        }

        private void AddMatrixButtons()
        {
            _rows.Add(new Row { Kind = "matrixbuttons" });
        }

        private void AddLogTable()
        {
            _rows.Add(new Row { Kind = "logtable" });
        }

        private void BuildInputManagerPage()
        {
            AddNote2("This is where you can configure the controls to use with the UnityEngine Input API.",
                "Consider using the new Input System Package instead.");
            AddSection("Axes");
            AddCheck("Use Physical Keys", true);
            AddNote2("Physical Keys enables keyboard layout independent mapping of key codes to physical keys.",
                "For example, '2' will be the key to the right of the L key no matter which key generates a '2' character.");
        }

        private void BuildMemoryPage()
        {
            AddWarnNote("Changing memory setup values can cause severe performance degradation.");

            if (_memTab == 0)
            {
                AddSection("Settings for Editor");
                AddWarnNote("Changing the memory setup for editor will update ProjectSettings/boot.config at next startup.");
            }
            else
            {
                AddIconBar();
            }

            AddSection("▼ Main Allocators");
            AddGroupHeader("Main Allocator", 10);
            AddUnitValue("Main Thread Block Size", "16", "MB", 20);
            AddUnitValue("Shared Thread Block Size", "16", "MB", 20);
            AddGroupHeader("Gfx Allocator", 10);
            AddUnitValue("Main Thread Block Size", "16", "MB", 20);
            AddUnitValue("Shared Thread Block Size", "16", "MB", 20);
            AddGroupHeader("Other Allocators", 10);
            AddUnitValue("File Cache Block Size", "4", "MB", 20);
            AddUnitValue("Type Tree Block Size", "2", "MB", 20);
            AddGroupHeader("Shared Bucket Allocator", 10);
            AddUnitValue("Bucket Allocator Granularity", "16", "B", 20);
            AddUnitValue("Bucket Allocator BucketCount", "8", "", 20);
            AddUnitValue("Bucket Allocator Block Size", "4", "MB", 20);
            AddUnitValue("Bucket Allocator Block Count", "1", "", 20);

            AddSection("▼ Fast Per Thread Temporary Allocators");
            AddUnitValue("Main Thread Block Size", "4", "KB");
            AddUnitValue("Job Worker Block Size", "256", "KB");
            AddUnitValue("Background Job Worker Block Size", "32", "KB");
            AddUnitValue("Preload Block Size", "256", "KB");
            AddUnitValue("Audio Worker Block Size", "64", "KB");
            AddUnitValue("Cloud Worker Block Size", "32", "KB");
            AddUnitValue("Gfx Thread Block Size", "256", "KB");
            AddUnitValue("GI Baking Block Size", "256", "KB");
            AddUnitValue("NonMain Worker Block Size", "64", "KB");
            AddUnitValue("Parallel Rendering Block Size", "256", "KB");

            AddSection("▼ Fast Thread Shared Temporary Allocators");
            AddUnitValue("Job Allocator Block Size", "2", "MB");
            AddUnitValue("Background Job Allocator Block Size", "2", "MB");
            AddUnitValue("Job Allocator Block Sizes on low memory platforms", "256", "KB");

            AddSection("▼ Profiler Allocators");
            AddUnitValue("Profiler Block Size", "16", "MB");
            AddUnitValue("Editor Profiler Block Size", "256", "KB");
            AddGroupHeader("Shared Profiler Bucket Allocator", 10);
            AddUnitValue("Bucket Allocator Granularity", "16", "B", 20);
            AddUnitValue("Bucket Allocator BucketCount", "8", "", 20);
            AddUnitValue("Bucket Allocator Block Size", "4", "MB", 20);
            AddUnitValue("Bucket Allocator Block Count", "1", "", 20);
        }

        private void BuildPackageManagerPage()
        {
            AddSection("▼ Advanced Settings");
            AddCheck("Enable Pre-release Packages", false);
            AddNoteLink("Pre-release packages are in the process of becoming stable and will be available as production-ready by the end of this LTS release. We recommend using these only for testing purposes and to give us direct feedback until then.", "Read more");

            AddSection("▼ Scoped Registries");
            AddNoteLink("By installing a scoped registry, you might give third parties access to your data.", "Read more");
            AddRegistryPanel();
        }

        private void BuildPhysicsPage()
        {
            AddVector3("Gravity", "0", "-9.81", "0");
            AddObjectField("Default Material", "None (Physics Material)");
            AddText("Bounce Threshold", "2");
            AddText("Default Max Depenetration Velocity", "10");
            AddText("Sleep Threshold", "0.005");
            AddText("Default Contact Offset", "0.01");
            AddText("Default Solver Iterations", "6");
            AddText("Default Solver Velocity Iterations", "1");
            AddCheck("Queries Hit Triggers", true);
            AddCheck("Queries Hit Backfaces", false);
            AddCheck("Enable Adaptive Force", false);
            AddDropdown("Contacts Generation",
                new[] { "Legacy Contacts Generation", "Persistent Contact Manifold" }, "Persistent Contact Manifold");
            AddDropdown("Simulation Mode", new[] { "Fixed Update", "Update", "Script" }, "Fixed Update");
            AddCheck("Auto Sync Transforms", false);
            AddCheck("Reuse Collision Callbacks", true);
            AddCheck("Invoke Collision Callbacks", true);
            AddVector3("Cloth Gravity", "0", "-9.81", "0");
            AddDropdown("Contact Pairs Mode",
                new[] { "Default Contact Pairs", "Enable Kinematic-Kinematic Pairs",
                        "Enable Kinematic Static Pairs", "Enable All Contact Pairs" }, "Default Contact Pairs");
            AddDropdown("Broadphase Type",
                new[] { "Sweep And Prune Broadphase", "Multibox Pruning Broadphase", "Automatic Box Pruning" },
                "Sweep And Prune Broadphase");

            AddSection("World Bounds");
            AddVector3("Center", "0", "0", "0");
            AddVector3("Extent", "250", "250", "250");

            AddText("World Subdivisions", "8");
            AddDropdown("Friction Type",
                new[] { "Patch Friction Type", "One Directional Friction Type", "Two Directional Friction Type" },
                "Patch Friction Type");
            AddCheck("Enable Enhanced Determinism", false);
            AddCheck("Enable Unified Heightmaps", true);
            AddCheck("Improved Patch Friction", false);
            AddDropdown("Solver Type",
                new[] { "Projected Gauss Seidel", "Temporal Gauss Seidel" }, "Projected Gauss Seidel");
            AddText("Default Max Angular Speed", "50");
            AddText("Fast Motion Threshold", "3.402823e+38");

            AddSection("Layer Collision Matrix");
            AddMatrix(8, true);
            AddMatrixButtons();
            AddCheck("Cloth Inter-Collision", false);
        }

        private void BuildPlayerPage()
        {
            if (_playerPlat == 2) BuildMiniGamePage();
            else BuildWindowsPlayerPage();
        }

        private void BuildWindowsPlayerPage()
        {
            AddText("Company Name", "DefaultCompany");
            AddText("Product Name", "My Project (4)");
            AddText("Version", "1.0");
            AddObjectField("Default Icon", "None (Texture 2D)");
            AddObjectField("Default Cursor", "None (Texture 2D)");
            AddVector2("Cursor Hotspot", "0", "0");
            AddIconBar();
            AddSubLabel(_playerPlat == 1 ? "Settings for Dedicated Server" : "Settings for Windows, Mac, Linux");

            AddSection("Icon");
            AddCheck("Override for Windows, Mac, Linux", false);
            AddDimLabel("1024x1024", 0);
            AddIconPanel();

            AddSection("▾ Resolution and Presentation");
            AddGroupHeader("Resolution", 10);
            AddDropdown("Fullscreen Mode",
                new[] { "Fullscreen Window", "Exclusive Fullscreen", "Maximized Window", "Windowed" },
                "Fullscreen Window", false, null, 20);
            AddCheck("Default Is Native Resolution", true, null, 20);
            AddCheck("Mac Retina Support", true, null, 20);
            AddCheck("Run In Background*", true, null, 20);
            AddGroupHeader("Standalone Player Options", 10);
            AddCheck("Capture Single Screen", false, null, 20);
            AddCheck("Use Player Log", true, null, 20);
            AddCheck("Resizable Window", true, null, 20);
            AddCheck("Visible In Background", true, null, 20);
            AddCheck("Allow Fullscreen Switch*", true, null, 20);
            AddCheck("Force Single Instance", false, null, 20);
            AddCheck("Use DXGI flip model swapchain for D3D11", true, null, 20);
            AddNote("Shared between multiple platforms.");

            AddSection("▾ Splash Image");
            AddObjectField("Virtual Reality Splash Image", "None (Texture 2D)", 20);
            AddGroupHeader("Splash Screen", 10);
            AddCheck("Show Splash Screen", true, null, 20);
            AddDropdown("Splash Style", new[] { "Dark on Light", "Light on Dark" }, "Light on Dark", false, null, 20);
            AddDropdown("Animation", new[] { "Static", "Dolly", "Custom" }, "Dolly", false, null, 20);
            AddCheck("Logos*", true, null, 20);
            AddCheck("Show Tuanjie Logo", true, null, 20);
            AddDropdown("Draw Mode", new[] { "Tuanjie Logo Below", "Unity Logo Below" },
                "Tuanjie Logo Below", false, null, 20);
            AddDropdown("Logos", new[] { "Unity Logo Below" }, "Unity Logo Below", false, null, 20);
            AddEmptyList();
            AddSection("Splash Screen Duration: 2");
            AddColorRow("Background*", Color.FromArgb(0, 0, 0), 20);
            AddSlider("Overlay Opacity", 55f, 100f, 20);
            AddColorRow("Background Color", Color.FromArgb(0, 0, 0), 20);
            AddCheck("Blur Background Image", true, null, 20);
            AddObjectField("Background Image", "None (Sprite)", 20);
            AddObjectField("Alternate Portrait Image*", "None (Sprite)", 20);

            AddSection("▾ Other Settings");
            AddGroupHeader("Rendering", 10);
            AddCheck("Parallel Rendering (Experimental)*", false, null, 20);
            AddDropdown("Color Space", new[] { "Gamma", "Linear" }, "Linear", false, null, 20);
            AddCheck("Use SRGB Backbuffer", false, null, 20);
            AddDropdown("MSAA Fallback", new[] { "Downgrade", "Upgrade" }, "Downgrade", false, null, 20);
            AddCheck("Auto Graphics API for Windows", true, null, 20);
            AddCheck("Auto Graphics API for Mac", true, null, 20);
            AddCheck("Auto Graphics API for Linux", true, null, 20);
            AddDropdown("Color Gamut for Mac*", new[] { "sRGB", "Display P3" }, "sRGB", false, null, 20);
            AddGroupHeader("sRGB", 10);
            AddCheck("Static Batching", true, null, 20);
            AddCheck("Dynamic Batching", false, null, 20);
            AddSlider("Sprite Batching Threshold", 300f, 1000f, 20);
            AddCheck("GPU Compute Skinning*", false, null, 20);
            AddCheck("Graphics Jobs", true, null, 20);
            AddDropdown("Lightmap Encoding",
                new[] { "Low Quality", "Normal Quality", "High Quality" }, "High Quality", false, null, 20);
            AddDropdown("HDR Cubemap Encoding",
                new[] { "Low Quality", "Normal Quality", "High Quality" }, "High Quality", false, null, 20);
            AddCheck("Lightmap Streaming", true, null, 20);
            AddSlider("Streaming Priority", 0f, 255f, 20);
            AddCheck("Frame Timing Stats", false, null, 20);
            AddCheck("OpenGL: Player GPU Recorders", true, null, 20);
            AddNote("On OpenGL, Player GPU Recorders may disable the GPU Profiler.");
            AddCheck("Allow HDR Display Output*", false, null, 20);
            AddCheck("Use HDR Display Output", false, null, 30, false, true);
            AddDropdown("Swap Chain Bit Depth", new[] { "Bit Depth 10", "Bit Depth 16" },
                "Bit Depth 10", false, null, 30);
            AddCheck("Virtual Texturing (Experimental)*", false, null, 20);
            AddCheck("Virtual Geometry Runtime", false, null, 30, false, true);
            AddDropdown("Virtual Geometry Data Encoding", new[] { "Flexible", "Fixed" },
                "Flexible", false, null, 30);
            AddCheck("360 Stereo Capture*", false, null, 20);
            AddCheck("Low Level Audio Debug Mode", false, null, 20);
            AddGroupHeader("Vulkan Settings", 10);
            AddCheck("SRGB Write Mode*", false, null, 20);
            AddText("Number of swapchain buffers*", "3", null, 20);
            AddCheck("Acquire swapchain image late as possible*", false, null, 10);
            AddCheck("Recycle command buffers*", true, null, 20);

            AddGroupHeader("Mac App Store Options", 0);
            AddCheck("Override Default Bundle Identifier", true, null, 20);
            AddText("Bundle Identifier", "com.DefaultCompany.2DProject", null, 20);
            AddText("Build", "0", null, 20);
            AddText("Category", "public.app-category.games", null, 20);
            AddCheck("Mac App Store Validation", true, null, 20);

            AddGroupHeader("Configuration", 0);
            AddDropdown("Scripting Backend", new[] { "Mono", "NET Framework", "NET Standard 2.1" },
                "Mono", false, null, 20);
            AddDropdown("Api Compatibility Level*", new[] { "NET Framework", "NET Standard 2.1" },
                "NET Standard 2.1", false, null, 20);
            AddDropdown("IL2CPP Code Generation", new[] { "Faster runtime", "Faster (smaller) builds" },
                "Faster runtime", false, null, 20);
            AddDropdown("C++ Compiler Configuration", new[] { "Use default", "Debug", "Release" },
                _playerPlat == 1 ? "Release" : "Use default", false, null, 20);
            AddCheck("Use Incremental GC", true, null, 20);
            AddDropdown("Allow downloads over HTTP*",
                new[] { "Not allowed", "Allowed in development builds", "Always allowed" },
                "Not allowed", false, null, 20);
            AddDropdown("Active Input Handling*",
                new[] { "Input Manager (Old)", "Input System Package (New)", "Both" },
                "Input Manager (Old)", false, null, 20);

            AddGroupHeader("Mac Configuration", 0);
            AddText("Camera Usage Description", "", null, 20);
            AddText("Microphone Usage Description", "", null, 20);
            AddText("Bluetooth Usage Description", "", null, 20);
            AddGroupHeader("▸ Supported URL schemes*", 0);

            AddGroupHeader("Shader Settings", 0);
            AddDropdown("Shader precision model*",
                new[] { "Use platform defaults for sampler precision",
                        "Use full sampler precision by default, lower precision explicitly declared" },
                "Use platform defaults for sampler precision", false, null, 20);
            AddCheck("Strict shader variant matching", false, null, 20);
            AddCheck("Keep Loaded Shaders Alive*", false, null, 20);
            AddGroupHeader("Shader Variant Loading Settings", 20);
            AddText("Default chunk size (MiB)", "16", null, 20);
            AddText("Default chunk count", "0", null, 20);
            AddCheck("Override", false, null, 20);

            AddGroupHeader("Script Compilation", 0);
            AddSubLabel("Scripting Define Symbols");
            AddEmptyList("Copy Defines|Revert|Apply");
            AddSubLabel("Additional Compiler Arguments");
            AddEmptyList("Copy Defines|Revert|Apply");
            AddCheck("Suppress Common Warnings", true, null, 20);
            AddCheck("Allow 'unsafe' Code", false, null, 20);
            AddCheck("Use Deterministic Compilation", true, null, 20);

            AddGroupHeader("Optimization", 0);
            AddCheck("Enable Dedicated Server Optimizations", false, null, 20);
            AddGroupHeader("▸ Preloaded Assets*", 20);
            AddDropdown("Managed Stripping Level", new[] { "Disabled", "Low", "Medium", "High" },
                "Disabled", false, null, 20);
            AddDropdown("Vertex Compression*",
                new[] { "None", "Everything", "Position", "Normal", "Tangent",
                        "Tex Coord 0", "Tex Coord 1", "Tex Coord 2", "Tex Coord 3" },
                "Normal, Tex Coord 0, Tex Coord 2, Tex Coord 3", false, null, 20);
            AddCheck("Optimize Mesh Data", false, null, 20);
            AddCheck("Texture MipMap Stripping", false, null, 20);

            AddGroupHeader("Stack Trace", 0);
            AddLogTable();

            AddGroupHeader("Tuanjie/Animation", 0);
            AddCheck("Add AnimationClip Package", false, null, 20);
            AddCheck("Add Play Package", false, null, 20);

            AddGroupHeader("Apply", 0);
            AddCheck("Clamp BlendShapes (Deprecated)*", false, null, 20);
            AddFootnote("* Shared setting between multiple platforms.");
        }

        private void AddTemplatesPanel()
        {
            _rows.Add(new Row { Kind = "templates" });
        }

        private void BuildMiniGamePage()
        {
            AddText("Company Name", "DefaultCompany");
            AddText("Product Name", "My Project (4)");
            AddText("Version", "1.0");
            AddObjectField("Default Icon", "None (Texture 2D)");
            AddObjectField("Default Cursor", "None (Texture 2D)");
            AddVector2("Cursor Hotspot", "0", "0");
            AddIconBar();
            AddSubLabel("Settings for MiniGame");

            AddSection("▸ Icon");
            AddDimLabel("Not applicable for the platform.", 0);

            AddSection("▾ Resolution and Presentation");
            AddGroupHeader("Resolution", 10);
            AddText("Default Canvas Width*", "960", null, 20);
            AddText("Default Canvas Height*", "600", null, 20);
            AddCheck("Run In Background*", true, null, 20);
            AddGroupHeader("WebGL Template", 10);
            AddTemplatesPanel();
            AddFootnote("* Shared setting between multiple platforms.");

            AddSection("▾ Splash Image");
            AddGroupHeader("Splash Screen", 10);
            AddCheck("Show Splash Screen", true, "Preview", 20);
            AddDropdown("Splash Style", new[] { "Light On Dark", "Dark On Light" },
                "Light On Dark", false, null, 20);
            AddDropdown("Animation", new[] { "Static", "Dolly", "Custom" }, "Dolly", false, null, 20);
            AddCheck("Logos*", true, null, 20);
            AddCheck("Show Tuanjie Logo", true, null, 20);
            AddDropdown("Draw Mode", new[] { "Tuanjie Logo Below", "Unity Logo Below" },
                "Tuanjie Logo Below", false, null, 20);
            AddDropdown("Logos", new[] { "Tuanjie Logo Below", "All Sequential" },
                "Tuanjie Logo Below", false, null, 20);
            AddEmptyList();
            AddSection("Splash Screen Duration: 2");
            AddColorRow("Background*", Color.FromArgb(0, 0, 0), 20);
            AddSlider("Overlay Opacity", 55f, 100f, 20);
            AddColorRow("Background Color", Color.FromArgb(0, 0, 0), 20);
            AddCheck("Blur Background Image", true, null, 20);
            AddObjectField("Background Image", "None (Sprite)", 20);
            AddObjectField("Alternate Portrait Image*", "None (Sprite)", 20);
            AddFootnote("* Shared setting between multiple platforms.");

            AddSection("▾ Other Settings");
            AddGroupHeader("Rendering", 10);
            AddCheck("Parallel Rendering (Experimental)*", false, null, 20);
            AddCheck("Enable BIR Thread (Experimental)*", false, null, 20);
            AddDropdown("Color Space", new[] { "Gamma", "Linear" }, "Linear", false, null, 20);
            AddCheck("Use SRGB Backbuffer", false, null, 20);
            AddCheck("Auto Graphics API*", false, null, 20);
            AddCheck("Static Batching", false, null, 20);
            AddCheck("Dynamic Batching", false, null, 20);
            AddSlider("Sprite Batching Threshold", 300f, 1000f, 20);
            AddDropdown("Mesh Skinning",
                new[] { "CPU", "GPU - Vertex Shader", "GPU - Compute",
                        "CPU (WebGL) + GPU Compute", "Vertex Shader (WebGL) + GPU Compute (recommended)" },
                "CPU", false, null, 20);
            AddGroupHeader("Graphics APIs", 10);
            AddText("", "WebGL 2", "+", 20);
            AddDropdown("Texture compression format", new[] { "ASTC", "DXT", "ETC2" },
                "ASTC", false, null, 20);
            AddDropdown("Lightmap Encoding",
                new[] { "Low Quality", "Normal Quality", "High Quality" }, "High Quality", false, null, 20);
            AddDropdown("HDR Cubemap Encoding",
                new[] { "Low Quality", "Normal Quality", "High Quality" }, "Low Quality", false, null, 20);
            AddCheck("Lightmap Streaming", true, null, 20);
            AddSlider("Streaming Priority", 0f, 255f, 20);
            AddCheck("Frame Timing Stats", false, null, 20);
            AddCheck("Virtual Texturing (Experimental)*", false, null, 20);
            AddCheck("360 Stereo Capture*", false, null, 20);
            AddCheck("Load/Store Action Debug Mode", false, null, 20);
            AddCheck("Enable Frame Timing Stats", false, null, 20);
            AddCheck("Enable shader optimizations", true, null, 20);
            AddCheck("Use mobile shaders", true, null, 20);
            AddCheck("Limit max visible lights to 16", true, null, 20);
            AddCheck("Declare len variables in shader", true, null, 20);
            AddCheck("Declare lmrcb as const", false, null, 20);
            AddCheck("Disable FB0 Depth Stencil (Experimental)", false, null, 20);

            AddGroupHeader("Configuration", 0);
            AddDropdown("Scripting Backend", new[] { "NET 8", "IL2CPP" }, "IL2CPP", false, null, 20);
            AddDropdown("Api Compatibility Level*", new[] { "NET Framework", "NET Standard 2.1" },
                "NET Standard 2.1", false, null, 20);
            AddDropdown("IL2CPP Code Generation", new[] { "Faster runtime", "Faster (smaller) builds" },
                "Faster runtime", false, null, 20);
            AddDropdown("C++ Compiler Configuration", new[] { "Debug", "Release", "Master" },
                "Release", false, null, 20);
            AddCheck("Use Incremental GC", true, null, 20);
            AddDropdown("Allow downloads over HTTP*",
                new[] { "Not allowed", "Allowed in development builds", "Always allowed" },
                "Not allowed", false, null, 20);
            AddDropdown("Active Input Handling*",
                new[] { "Input Manager (Old)", "Input System Package (New)", "Both" },
                "Input Manager (Old)", false, null, 20);

            AddGroupHeader("Shader Settings", 0);
            AddDropdown("Shader precision model*",
                new[] { "Use platform defaults for sampler precision",
                        "Use full sampler precision by default, lower precision explicitly declared" },
                "Use platform defaults for sampler precision", false, null, 20);
            AddCheck("Deterministic Depth", false, null, 20);
            AddCheck("Strict shader variant matching", false, null, 20);
            AddCheck("Keep Loaded Shaders Alive*", false, null, 20);
            AddGroupHeader("Shader Variant Loading Settings", 20);
            AddText("Default chunk size (MiB)", "16", null, 20);
            AddText("Default chunk count", "0", null, 20);
            AddCheck("Override", false, null, 20);

            AddGroupHeader("Script Compilation", 0);
            AddSubLabel("Scripting Define Symbols");
            AddEmptyList("Copy Defines|Revert|Apply");
            AddSubLabel("Additional Compiler Arguments");
            AddEmptyList("Copy Defines|Revert|Apply");
            AddCheck("Suppress Common Warnings", true, null, 20);
            AddCheck("Allow 'unsafe' Code", false, null, 20);
            AddCheck("Use Deterministic Compilation", true, null, 20);

            AddGroupHeader("Optimization", 0);
            AddCheck("Prebake Collision Meshes*", false, null, 20);
            AddGroupHeader("▸ Preloaded Assets*", 20);
            AddCheck("Strip Engine Code", true, null, 20);
            AddDropdown("Managed Stripping Level",
                new[] { "Minimal", "Low", "Medium", "High", "Extensive (Experimental)" },
                "Low", false, null, 20);
            AddCheck("Log Stripped Method for Debug", false, null, 20);
            AddCheck("Preserve NUnit Event Delegate", false, null, 20);
            AddCheck("Optimize Type Tree Memory Usage", false, null, 20);
            AddCheck("Use Strong Pops", false, null, 20);
            AddDropdown("Vertex Compression*",
                new[] { "None", "Everything", "Position", "Normal", "Tangent",
                        "Tex Coord 0", "Tex Coord 1", "Tex Coord 2", "Tex Coord 3" },
                "Normal, Tex Coord 0, Tex Coord 2, Tex Coord 3", false, null, 20);
            AddCheck("Optimize Mesh Data*", false, null, 20);
            AddCheck("Texture MipMap Stripping*", false, null, 20);

            AddGroupHeader("Stack Trace*", 0);
            AddLogTable();

            AddGroupHeader("Tuanjie/Animation", 0);
            AddCheck("Add AnimationClip Package", false, null, 20);
            AddCheck("Add Play Package", false, null, 20);

            AddSection("▾ Publishing Settings");
            AddCheck("Enable JOB Worker (Experimental)*", false, null, 20);
            AddDropdown("Enable Exceptions*",
                new[] { "None", "Explicitly Thrown Exceptions Only", "Full Without Stacktrace",
                        "Full With Stacktrace", "Warm Exception" },
                "Explicitly Thrown Exceptions Only", false, null, 20);
            AddCheck("Enable Exceptions Only For User Codes", false, null, 20);
            AddCheck("Use Slim Format for global-metadata.dat", false, null, 20);
            AddDropdown("Compression Format", new[] { "Brotli", "Gzip", "Disabled" },
                "Brotli", false, null, 20);
            AddCheck("Name Files As Hashes", false, null, 20);
            AddCheck("Data Caching", false, null, 20);
            AddDropdown("Debug Symbols", new[] { "Off", "External", "Embedded" }, "Off", false, null, 20);
            AddCheck("Show Diagnostics Overlay", false, null, 20);
            AddCheck("Decompression Fallback", false, null, 20);
            AddText("Initial Memory Size", "32", null, 20);
            AddDropdown("Memory Growth Mode", new[] { "None", "Linear", "Geometric" },
                "Geometric", false, null, 20);
            AddDropdown("Power Preference", new[] { "Default", "Low Power", "High Performance" },
                "High Performance", false, null, 20);
            AddText("Maximum Memory Size", "2048", null, 20);
            AddCheck("Enable Geometric Memory Growth Cap", false, null, 20);
            AddText("Geometric Memory Growth Cap", "96", null, 20);
            AddCheck("SIMD", false, null, 20);

            AddFootnote("* Shared setting between multiple platforms.");
        }

        private void BuildPresetManagerPage()
        {
            _rows.Add(new Row { Kind = "presetbtn" });
        }

        private void BuildQualityPage()
        {
            _rows.Add(new Row { Kind = "qlevels" });
            _rows.Add(new Row { Kind = "qadd" });
            AddText("Current Active Quality Level", "Ultra", null, 0);

            AddGroupHeader("Rendering", 0);
            AddObjectField("Render Pipeline Asset", "None (Render Pipeline Asset)", 10);
            AddText("Pixel Light Count", "4", null, 10);
            AddCheck("Real-time Reflection Probes", false, null, 10);
            AddText("Resolution Scaling Fixed DPI Factor", "1", null, 10);
            AddDropdown("VSync Count",
                new[] { "Don't Sync", "Every V Blank", "Every Second V Blank" },
                "Every V Blank", false, null, 10);
            AddDropdown("Anti Aliasing",
                new[] { "Disabled", "2x Multi Sampling", "4x Multi Sampling", "8x Multi Sampling" },
                "2x Multi Sampling", false, null, 10);

            AddGroupHeader("Textures", 0);
            AddDropdown("Global Mipmap Limit",
                new[] { "Full Resolution", "Half Resolution", "Quarter Resolution", "Eighth Resolution" },
                "Full Resolution", false, null, 10);
            AddSubLabel("Mipmap Limit Groups");
            AddEmptyList("+");
            AddGroupHeader("Anisotropic Textures", 0);
            AddDropdown("Anisotropic Textures", new[] { "Forced On", "Per Texture", "Disabled" },
                "Forced On", false, null, 10);
            AddCheck("Texture Streaming", false, null, 10);

            AddGroupHeader("Particles", 0);
            AddCheck("Soft Particles", true, null, 10);
            AddDimLabel("Soft Particles require either the Deferred Shading rendering path or Cameras that render depth textures.", 10);
            AddText("Particle Raycast Budget", "4096", null, 10);

            AddGroupHeader("Terrain", 0);
            AddCheck("Billboards Face Camera Position", false, null, 10);
            AddCheck("Use Legacy Details Distribution", false, null, 10);
            AddGroupHeader("Terrain Setting Overrides", 10);
            AddSlider("Base Map Distance", 1000f, 2000f, 20);
            AddSlider("Detail Distance", 80f, 250f, 20);
            AddSlider("Detail Density Scale", 1f, 10f, 20);
            AddSlider("Tree Distance", 5000f, 5000f, 20);
            AddDimLabel("Billboard Start", 20);
            AddSlider("Fade Length", 5f, 20f, 20);
            AddSlider("Max Mesh Trees", 50f, 1000f, 20);

            AddGroupHeader("Shadows", 0);
            AddDropdown("Shadowmask Mode", new[] { "Shadowmask", "Distance Shadowmask" },
                "Distance Shadowmask", false, null, 10);
            AddDropdown("Shadows", new[] { "Disable Shadows", "Hard Shadows Only", "Hard and Soft Shadows" },
                "Hard and Soft Shadows", false, null, 10);
            AddDropdown("Shadow Resolution",
                new[] { "Low Resolution", "Medium Resolution", "High Resolution", "Very High Resolution" },
                "High Resolution", false, null, 10);
            AddDropdown("Shadow Projection", new[] { "Stable Fit", "Close Fit" }, "Stable Fit", false, null, 10);
            AddText("Shadow Near Plane Offset", "3", null, 10);
            AddDropdown("Shadow Cascades", new[] { "No Cascades", "Two Cascades", "Four Cascades" },
                "Four Cascades", false, null, 10);
            _rows.Add(new Row { Kind = "cascade" });

            AddGroupHeader("Async Asset Upload", 10);
            AddText("Time Slice", "2", null, 20);
            AddText("Buffer Size", "16", null, 20);
            AddCheck("Persistent Buffer", false, null, 20);

            AddGroupHeader("Level of Detail", 10);
            AddText("LOD Bias", "2", null, 20);
            AddText("Maximum LOD Level", "0", null, 20);
            AddCheck("LOD Cross Fade", true, null, 20);

            AddGroupHeader("Meshes", 10);
            AddDropdown("Skin Weights", new[] { "1 Bone", "2 Bones", "4 Bones", "Unlimited" },
                "Unlimited", false, null, 20);
        }

        private void BuildSceneTemplatePage()
        {
            AddDropdown("New Scene Menu", new[] { "New Scene Dialog", "Built-in Scene" },
                "New Scene Dialog", false, null, 0);
            AddGroupHeader("Default types", 0);
            string[] types =
            {
                "AnimationClip", "Animations.AnimatorController", "AnimatorOverrideController",
                "Audio.AudioMixerController", "Cubemap", "GameObject", "LightingSettings", "Material",
                "PhysicMaterial", "PhysicsMaterial2D", "Rendering.PostProcessing.PostProcessProfile",
                "Rendering.PostProcessing.PostProcessResources", "Rendering.VolumeProfile",
                "SceneAsset", "Texture", "Texture2D", "Timeline.TimelineAsset"
            };
            foreach (string tp in types)
                _rows.Add(new Row { Kind = "typerow", Label = tp, Value = "1", Link = "Remove" });
            AddCheck("All Other Types", false, null, 0);
            _rows.Add(new Row { Kind = "addtype" });
            _rows.Add(new Row { Kind = "revertbtn", Label = "Revert Defaults" });
        }

        private void BuildScriptOrderPage()
        {
            AddDimLabel("Add scripts to the custom order and drag them to reorder.", 0);
            AddDimLabel("", 0);
            AddDimLabel("Scripts in the custom order can execute before or after the default time and are executed from top to bottom.", 0);
            AddDimLabel("All other scripts execute at the default time in the order they are loaded.", 0);
            AddDimLabel("(Changing the order of a script may modify the meta data for more than one script.)", 0);

            _rows.Add(new Row { Kind = "soheader" });
            _rows.Add(new Row { Kind = "sorow", Label = "UnityEngine.Events.EventSystem", Value = "-1000" });
            _rows.Add(new Row { Kind = "sorow", Label = "TMPro.TextContainer", Value = "-110" });
            _rows.Add(new Row { Kind = "sorow", Label = "TMPro.TextMeshPro", Value = "+105" });
            _rows.Add(new Row { Kind = "sorow", Label = "TMPro.TextMeshProUGUI", Value = "+105" });
            _rows.Add(new Row { Kind = "sorow", Label = "UnityEngine.UI.CanvasUpdateRegistry", Value = "+105" });
            _rows.Add(new Row { Kind = "sospacer" });
            _rows.Add(new Row { Kind = "soheader" });
            _rows.Add(new Row { Kind = "sorow", Label = "UnityEngine.UI.ToggleGroup", Value = "10" });
            _rows.Add(new Row { Kind = "soplus" });
            _rows.Add(new Row { Kind = "sobuttons" });
        }

        private void BuildPhysics2DPage()
        {
            if (_p2dTab == 0)
            {
                AddVector2("Gravity", "0", "-9.81");
                AddObjectField("Default Material", "None (Physics Material 2D)");
                AddText("Velocity Iterations", "8");
                AddText("Position Iterations", "3");
                AddText("Velocity Threshold", "1");
                AddText("Max Linear Correction", "0.2");
                AddText("Max Angular Correction", "0.2");
                AddText("Max Translation Speed", "100");
                AddText("Max Rotation Speed", "360");
                AddText("Baumgarte Scale", "0.2");
                AddText("Baumgarte Time Of Impact Scale", "0.75");
                AddText("Time To Sleep", "0.5");
                AddText("Linear Sleep Tolerance", "0.01");
                AddText("Angular Sleep Tolerance", "2");
                AddText("Default Contact Offset", "0.01");
                AddCheck("Queries Hit Triggers", true);
                AddCheck("Queries Start In Colliders", true);
                AddCheck("Callbacks On Disable", false);
                AddCheck("Reuse Collision Callbacks", true);
                AddCheck("Auto Sync Transforms", false);
                AddDropdown("Simulation Mode", new[] { "FixedUpdate", "Update", "Script" }, "FixedUpdate");
                AddDropdown("Simulation Layers",
                    new[] { "Nothing", "Everything", "Default", "TransparentFX", "Ignore Raycast", "Water", "UI" },
                    "Everything");
                AddDropdown("Gizmos",
                    new[] { "All Gizmos", "Nothing", "All Colliders", "Colliders Outlined", "Colliders Filled",
                            "Colliders Sleeping", "Collider Contacts", "Collider Bounds" },
                    "Colliders Outlined, Colliders Sleeping");
                AddSection("▸ Multithreading");
            }
            else
            {
                AddMatrix(5, true);
                AddMatrixButtons();
            }
        }

        // ---------- Services / Tags / TMP / Timeline / UI Builder 行 ----------

        private void AddSHead(string label)
        {
            _rows.Add(new Row { Kind = "shead", Label = label });
        }

        private void AddDivider()
        {
            _rows.Add(new Row { Kind = "divider" });
        }

        private void AddInfoLabel(string label)
        {
            _rows.Add(new Row { Kind = "infolabel", Label = label });
        }

        private void AddLabel(string label)
        {
            _rows.Add(new Row { Kind = "label", Label = label });
        }

        private void AddSButton(string label)
        {
            _rows.Add(new Row { Kind = "sbtn", Label = label });
        }

        private void AddPara(string text)
        {
            _rows.Add(new Row { Kind = "para", Label = text });
        }

        private void AddPara3(string text)
        {
            _rows.Add(new Row { Kind = "para3", Label = text });
        }

        private void AddLinkLine(string text)
        {
            _rows.Add(new Row { Kind = "linkline", Label = text });
        }

        private void AddImportButton(string text)
        {
            _rows.Add(new Row { Kind = "importbtn", Label = text });
        }

        private void AddLeftCheck(string label, bool initial)
        {
            string key = NextKey(label);
            bool val;
            if (!_checks.TryGetValue(key, out val)) { val = initial; _checks[key] = val; }
            _rows.Add(new Row { Kind = "leftcheck", Control = "check", Label = label, Key = key });
        }

        private void AddNoteBox(string line1, string line2)
        {
            _rows.Add(new Row { Kind = "notebox", Label = line1 + "|" + line2 });
        }

        private void AddStackedDropdown(string label, string[] options, string initial)
        {
            string key = NextKey(label);
            string val;
            if (!_texts.TryGetValue(key, out val)) { val = initial; _texts[key] = val; }
            _rows.Add(new Row
            {
                Kind = "stacked", Control = "dropdown", Label = label, Key = key,
                Value = val, Options = options
            });
        }

        private void AddTagSection(string label)
        {
            _rows.Add(new Row { Kind = "tagsect", Label = label });
        }

        private void AddTagBox()
        {
            _rows.Add(new Row { Kind = "tagbox", Label = "List is Empty" });
        }

        private void AddTagSortRow()
        {
            string key = NextKey("sorting layer 0");
            string val;
            if (!_texts.TryGetValue(key, out val)) { val = "Default"; _texts[key] = val; }
            _rows.Add(new Row
            {
                Kind = "tagsort", Control = "text", Label = "Layer 0", Key = key, Value = val
            });
        }

        private void AddLayerRow(int index)
        {
            string label = (index <= 2 || index == 4 || index == 5)
                ? "Builtin Layer " + index
                : "User Layer " + index;
            string[] builtinNames = { "Default", "TransparentFX", "Ignore Raycast", "", "Water", "UI" };
            string name = index < builtinNames.Length ? builtinNames[index] : "";
            string key = NextKey(label);
            string val;
            if (!_texts.TryGetValue(key, out val)) { val = name; _texts[key] = val; }
            _rows.Add(new Row
            {
                Kind = "layerrow", Control = "text", Label = label, Key = key, Value = val, Dim = true
            });
        }

        private void BuildServicesPage()
        {
            AddSHead("Services General Settings");
            AddInfoLabel("Project Name");
            AddInfoLabel("Unity Organization");
            AddDivider();
            AddLabel("Unity Project ID");
            AddSButton("Unlink project");
            AddDivider();
            AddGroupHeader("Members", 0);
            AddPara("Use the web dashboard to add and remove project members.");
            AddLinkLine("Dashboard");
            AddDivider();
            AddLabel("Will this app be targeted to children as defined by applicable laws?");
            AddStackedDropdown("Please select", new[] { "Please select", "Yes", "No" }, "Please select");
            AddLinkLine("Learn more about COPPA compliance");
        }

        private void BuildTagsLayersPage()
        {
            AddTagSection("Tags");
            AddTagBox();
            AddTagSection("Sorting Layers");
            AddTagSortRow();
            AddTagSection("Layers");
            for (int i = 0; i < 32; i++) AddLayerRow(i);
        }

        private void BuildTextMeshProPage()
        {
            AddGroupHeader("TMP Essentials", 0);
            AddPara3("This appears to be the first time you access TextMesh Pro, as such we need to add resources to your project that are essential for using TextMesh Pro. These new resources will be placed at the root of your project in the \"TextMesh Pro\" folder.");
            AddImportButton("Import TMP Essentials");
            AddGroupHeader("TMP Examples & Extras", 0);
            AddPara3("The Examples & Extras package contains addition resources and examples that will make discovering and learning about TextMesh Pro's powerful features easier. These additional resources will be placed in the same folder as the TMP essential resources.");
            AddImportButton("Import TMP Examples & Extras");
        }

        private void BuildTimePage()
        {
            AddText("Fixed Timestep", "0.02", null, 0, 150);
            AddText("Maximum Allowed Timestep", "0.3333333", null, 0, 150);
            AddText("Time Scale", "1", null, 0, 150);
            AddText("Maximum Particle Timestep", "0.03", null, 0, 150);
        }

        private void BuildTimelinePage()
        {
            AddGroupHeader("Timeline Asset", 0);
            AddDropdown("Default frame rate",
                new[]
                {
                    "Film: 24 fps", "Film NTSC: 23.97 fps", "PAL: 25 fps", "HD: 30 fps",
                    "NTSC: 29.97 fps", "Interlaced PAL: 50 fps", "Game: 60 fps",
                    "Interlaced NTSC: 59.94 fps"
                }, "Game: 60 fps");
            Row row = _rows[_rows.Count - 1];
            row.FieldW = 255;
            row.Trail = "60";
        }

        private void BuildUiBuilderPage()
        {
            AddLeftCheck("Enable Editor Extension Authoring by Default", false);
            AddNoteBox("This setting affects new files, and files that you open in the UI Builder for the first time.",
                "To enable/disable Editor extension authoring for an open file, select the canvas and edit its properties in the Inspector.");
            AddLeftCheck("Disable Viewport Zooming via Mouse Wheel/Trackpad", false);
        }

        private void BuildVersionControlPage()
        {
            AddDropdown("Mode",
                new[] { "Visible Meta Files", "Hidden Meta Files", "Perforce" },
                "Visible Meta Files");
        }

        private void BuildUnityVcsPage()
        {
            AddLabelButton("Unity VCS is enabled", "Disable");
            AddDivider();
            AddCheck("Show Unity Version Control button in toolbar", true);
        }

        private void BuildVisualScriptingPage()
        {
            AddImportButton("Initialize Visual Scripting");
        }

        private void BuildXrPluginsPage()
        {
            AddNoteBox("In order to use the new XR Plug-in system you need to install the XR Plug-in Management package. Clicking the button below will install the latest XR Plug-in Management package and allow you to configure your project for XR.", "");
            _rows[_rows.Count - 1].Kind = "noteboxbig";
            AddImportButton("Install XR Plug-in Management");
        }

        private void AddLabelButton(string label, string buttonText)
        {
            _rows.Add(new Row { Kind = "labelbtn", Label = label, Value = buttonText });
        }

        // ==================== 绘制 ====================

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Bg);

            // 右侧页面：先绘制滚动内容，再补画页头、标题栏与左侧列表，
            // 避免 TextRenderer 不受裁剪区限制导致滚动文字溢出到页头。
            using (var b = new SolidBrush(Bg))
                g.FillRectangle(b, _rPage);

            if (CurrentCategory == "Adaptive Performance")
                PaintAdaptivePerformancePage(g);
            else
                PaintSettingsPage(g);

            var head = new Rectangle(_rPage.Left, _rPage.Top, _rPage.Width, Px(34));
            using (var b = new SolidBrush(HeaderBg))
                g.FillRectangle(b, head);
            using (var p = new Pen(Color.FromArgb(46, 46, 46)))
                g.DrawLine(p, head.Left, head.Bottom, head.Right, head.Bottom);
            TextRenderer.DrawText(g, CurrentCategory, _fontPage,
                new Rectangle(head.Left + Px(14), head.Top, head.Width - Px(60), head.Height),
                Color.FromArgb(240, 240, 240),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            DrawHeaderIcons(g, head);

            using (var b = new SolidBrush(TitleBg))
                g.FillRectangle(b, _rTitle);
            using (var p = new Pen(Color.FromArgb(38, 38, 38)))
                g.DrawLine(p, 0, _rTitle.Bottom - 1, _rTitle.Right, _rTitle.Bottom - 1);
            TextRenderer.DrawText(g, "Project Settings", _fontTitle,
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

            // 左侧分类
            using (var b = new SolidBrush(SideBg))
                g.FillRectangle(b, _rSide);
            using (var p = new Pen(Color.FromArgb(36, 36, 36)))
                g.DrawLine(p, _rSide.Right - 1, _rSide.Top, _rSide.Right - 1, _rSide.Bottom);

            for (int i = 0; i < _catRects.Length; i++)
            {
                Rectangle r = _catRects[i];
                if (i == _selected)
                {
                    using (var b = new SolidBrush(Accent))
                        g.FillRectangle(b, r);
                }
                else if (_hot == "cat:" + i)
                {
                    using (var b = new SolidBrush(Color.FromArgb(62, 62, 62)))
                        g.FillRectangle(b, r);
                }

                int indent = Px(16);
                if (Categories[i] == "Version Control")
                {
                    int tx = r.Left + Px(8);
                    int ty = r.Top + r.Height / 2;
                    using (var b = new SolidBrush(Color.FromArgb(170, 170, 170)))
                    {
                        if (_vcOpen)
                            g.FillPolygon(b, new[]
                            {
                                new PointF(tx, ty - Px(2)), new PointF(tx + Px(7), ty - Px(2)),
                                new PointF(tx + Px(7) / 2f, ty + Px(2))
                            });
                        else
                            g.FillPolygon(b, new[]
                            {
                                new PointF(tx + Px(1), ty - Px(4)), new PointF(tx + Px(1), ty + Px(4)),
                                new PointF(tx + Px(5), ty)
                            });
                    }
                    indent = Px(20);
                }
                else if (Categories[i] == "Unity Version Control Settings")
                {
                    indent = Px(30);
                }

                TextRenderer.DrawText(g, Categories[i], _font,
                    new Rectangle(r.Left + indent, r.Top, r.Width - indent - Px(8), r.Height),
                    i == _selected ? Color.White : TextColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }
        }

        private void PaintAdaptivePerformancePage(Graphics g)
        {
            var info = new Rectangle(_rPage.Left + Px(16), _rPage.Top + Px(50), _rPage.Width - Px(32), Px(70));
            using (var b = new SolidBrush(Color.FromArgb(44, 44, 44)))
                g.FillRectangle(b, info);
            using (var p = new Pen(Color.FromArgb(80, 80, 80)))
                g.DrawRectangle(p, info.Left, info.Top, info.Width - 1, info.Height - 1);
            DrawInfoIcon(g, new Rectangle(info.Left + Px(12), info.Top + Px(12), Px(15), Px(15)));
            TextRenderer.DrawText(g,
                "In order to use Adaptive Performance you need to install the Adaptive Performance package.\n"
                + "Clicking the button below will install the latest Adaptive Performance package and allow you\n"
                + "to configure your project for Adaptive Performance.",
                _font, new Rectangle(info.Left + Px(38), info.Top + Px(10), info.Width - Px(50), info.Height - Px(14)),
                Color.FromArgb(214, 214, 214),
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak);

            TextRenderer.DrawText(g, "Read more", _font, _rReadMore,
                _hot == "readmore" ? Color.White : LinkBlue,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            bool hover = _hot == "install";
            Theme.FillRound(g, _rInstall, Px(3), hover ? Color.FromArgb(70, 70, 70) : Color.FromArgb(60, 60, 60));
            Theme.DrawRound(g, new RectangleF(_rInstall.X + 0.5f, _rInstall.Y + 0.5f, _rInstall.Width - 1, _rInstall.Height - 1),
                Px(3), Color.FromArgb(110, 110, 110));
            TextRenderer.DrawText(g, "Install Adaptive Performance", _font, _rInstall,
                Color.FromArgb(232, 232, 232),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private void PaintSettingsPage(Graphics g)
        {
            if (IsBurst) PaintBurstTabs(g);
            if (IsMemory) PaintMemoryTabs(g);
            if (IsPhysics2D) PaintPhysics2DTabs(g);

            int xLabel = _rPage.Left + Px(14);
            int xValue = _rPage.Left + Px(IsBurst ? 330 : 255);
            int fieldW = _rPage.Right - Px(12) - xValue;
            int fieldH = Px(17);

            var clip = new Rectangle(_rPage.Left + 1, RowsTop - Px(2), _rPage.Width - 2, _rPage.Bottom - RowsTop + Px(2));
            GraphicsState state = g.Save();
            g.SetClip(clip);

            int y = RowsTop - _scroll;
            for (int i = 0; i < _rows.Count; i++)
            {
                Row r = _rows[i];
                int h = RowHeight(r);
                r.Rect = new Rectangle(_rPage.Left, y, _rPage.Width, h);
                r.Field = new Rectangle(xValue, y + (h - fieldH) / 2, fieldW, fieldH);
                r.LinkRect = Rectangle.Empty;
                if (r.FieldW > 0)
                    r.Field = new Rectangle(xValue, y + (h - fieldH) / 2, Px(r.FieldW), fieldH);
                if (r.Control == "check")
                    r.Field = new Rectangle(xValue + Px(5), y + (h - Px(14)) / 2, Px(14), Px(14));
                else if (r.Control == "objectfull")
                    r.Field = new Rectangle(xLabel, y + (h - fieldH) / 2, _rPage.Width - Px(28), fieldH);

                switch (r.Kind)
                {
                    case "section":
                        if (CurrentCategory == "Player")
                        {
                            using (var b = new SolidBrush(Color.FromArgb(78, 128, 180)))
                                g.FillRectangle(b, xLabel - Px(8), y + Px(6), Px(3), Px(16));
                        }
                        TextRenderer.DrawText(g, r.Label, _fontBold,
                            new Rectangle(xLabel + Px(r.Indent), y + Px(6), _rPage.Width - Px(28), Px(18)),
                            SectionColor,
                            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding);
                        if (r.Link != null) DrawRightLink(g, r, xLabel);
                        break;
                    case "grouph":
                        TextRenderer.DrawText(g, r.Label, _fontBold,
                            new Rectangle(xLabel + Px(r.Indent), y + Px(3), _rPage.Width - Px(30), Px(16)),
                            Color.FromArgb(206, 206, 206),
                            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding);
                        break;
                    case "registry":
                        PaintRegistry(g, new Rectangle(xLabel, y + Px(2), _rPage.Width - Px(28), h - Px(4)), xLabel);
                        break;
                    case "matrix":
                        {
                            string[] mv = (r.Value ?? "8|1").Split('|');
                            PaintMatrix(g, xLabel, y, h, int.Parse(mv[0]), mv[1] == "1");
                        }
                        break;
                    case "matrixbuttons":
                        PaintMatrixButtons(g, xLabel, y, h);
                        break;
                    case "iconpanel":
                        PaintIconPanel(g, new Rectangle(xLabel, y + Px(2), _rPage.Width - Px(28), h - Px(6)));
                        break;
                    case "logtable":
                        PaintLogTable(g, xLabel, y);
                        break;
                    case "templates":
                        PaintTemplatesPanel(g, xLabel, y);
                        break;
                    case "typerow":
                        {
                            TextRenderer.DrawText(g, r.Label, _font,
                                new Rectangle(xLabel + Px(2), y, Math.Max(Px(60), xValue - xLabel - Px(14)), h), TextColor,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                            var box = new Rectangle(xValue, y + Px(3), Px(13), Px(13));
                            using (var b = new SolidBrush(FieldBg))
                                g.FillRectangle(b, box);
                            using (var p = new Pen(Color.FromArgb(96, 96, 96)))
                                g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                            using (var p = new Pen(Color.FromArgb(214, 214, 214), Math.Max(1f, Px(1))))
                            {
                                g.DrawLine(p, box.Left + Px(3), box.Top + Px(6), box.Left + Px(6), box.Top + Px(9));
                                g.DrawLine(p, box.Left + Px(6), box.Top + Px(9), box.Left + Px(10), box.Top + Px(3));
                            }
                            if (r.Link != null)
                                TextRenderer.DrawText(g, r.Link, _font,
                                    new Rectangle(_rPage.Right - Px(80), y, Px(60), h),
                                    Color.FromArgb(150, 150, 150),
                                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "addtype":
                        {
                            var btn = new Rectangle(xLabel, y + Px(2), Px(56), Px(17));
                            using (var b = new SolidBrush(Color.FromArgb(58, 58, 58)))
                                g.FillRectangle(b, btn);
                            using (var p = new Pen(Color.FromArgb(80, 80, 80)))
                                g.DrawRectangle(p, btn.Left, btn.Top, btn.Width - 1, btn.Height - 1);
                            TextRenderer.DrawText(g, "Add type:", _font, btn, LabelColor,
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "revertbtn":
                        {
                            var btn = new Rectangle(xLabel, y + Px(6), Px(92), Px(18));
                            using (var b = new SolidBrush(Color.FromArgb(58, 58, 58)))
                                g.FillRectangle(b, btn);
                            using (var p = new Pen(Color.FromArgb(80, 80, 80)))
                                g.DrawRectangle(p, btn.Left, btn.Top, btn.Width - 1, btn.Height - 1);
                            TextRenderer.DrawText(g, r.Label ?? "Revert Defaults", _font, btn, LabelColor,
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "soheader":
                        {
                            var bar = new Rectangle(xLabel, y + Px(1), _rPage.Right - Px(26) - xLabel, Px(16));
                            using (var b = new SolidBrush(Color.FromArgb(64, 64, 64)))
                                g.FillRectangle(b, bar);
                            TextRenderer.DrawText(g, "Default Time", _font, bar, Color.FromArgb(200, 200, 200),
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "sospacer":
                        break;
                    case "sorow":
                        {
                            TextRenderer.DrawText(g, r.Label, _font,
                                new Rectangle(xLabel, y, Px(300), h), TextColor,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            var box = new Rectangle(_rPage.Right - Px(96), y + Px(1), Px(52), Px(16));
                            using (var b = new SolidBrush(FieldBg))
                                g.FillRectangle(b, box);
                            using (var p = new Pen(FieldBorder))
                                g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                            TextRenderer.DrawText(g, r.Value, _font,
                                new Rectangle(box.Left, box.Top, box.Width - Px(6), box.Height),
                                FieldText,
                                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            int ax = box.Right + Px(6);
                            using (var p = new Pen(Color.FromArgb(170, 170, 170), Math.Max(1f, Px(1))))
                            {
                                g.DrawLine(p, ax, y + Px(5), ax + Px(5), y + Px(8));
                                g.DrawLine(p, ax + Px(5), y + Px(8), ax + Px(10), y + Px(5));
                                g.DrawLine(p, ax, y + Px(13), ax + Px(5), y + Px(10));
                                g.DrawLine(p, ax + Px(5), y + Px(10), ax + Px(10), y + Px(13));
                            }
                        }
                        break;
                    case "soplus":
                        TextRenderer.DrawText(g, "+", _fontBold,
                            new Rectangle(_rPage.Right - Px(120), y, Px(20), Px(18)),
                            Color.FromArgb(200, 200, 200),
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        break;
                    case "sobuttons":
                        {
                            int ry = y + Px(6);
                            TextRenderer.DrawText(g, "Revert", _font,
                                new Rectangle(_rPage.Right - Px(140), ry, Px(56), Px(18)),
                                Color.FromArgb(180, 180, 180),
                                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            TextRenderer.DrawText(g, "Apply", _font,
                                new Rectangle(_rPage.Right - Px(70), ry, Px(50), Px(18)),
                                Color.FromArgb(180, 180, 180),
                                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "cascade":
                        {
                            int left = xLabel + Px(40), right = _rPage.Right - Px(18);
                            double[] ratios = { 0.067, 0.133, 0.267, 0.533 };
                            string[] texts = { "6.7%", "13.3%", "26.7%", "53.3%" };
                            Color[] fills =
                            {
                                Color.FromArgb(78, 96, 118), Color.FromArgb(104, 118, 86),
                                Color.FromArgb(120, 92, 82), Color.FromArgb(126, 88, 108)
                            };
                            int cx = left;
                            for (int ci = 0; ci < ratios.Length; ci++)
                            {
                                int cw = (int)Math.Round((right - left) * ratios[ci]);
                                var seg = new Rectangle(cx, y + Px(3), cw, Px(18));
                                using (var b = new SolidBrush(fills[ci]))
                                    g.FillRectangle(b, seg);
                                using (var p = new Pen(Color.FromArgb(150, 150, 150)))
                                    g.DrawRectangle(p, seg.Left, seg.Top, seg.Width - 1, seg.Height - 1);
                                TextRenderer.DrawText(g, texts[ci], _font, seg, Color.FromArgb(225, 225, 225),
                                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                                cx += cw;
                            }
                        }
                        break;
                    case "presetbtn":
                        {
                            int bw = Px(140), bh = Px(20);
                            var btn = new Rectangle(_rPage.Left + (_rPage.Width - bw) / 2, y + Px(10), bw, bh);
                            using (var b = new SolidBrush(Color.FromArgb(96, 96, 96)))
                                g.FillRectangle(b, btn);
                            using (var p = new Pen(Color.FromArgb(120, 120, 120)))
                                g.DrawRectangle(p, btn.Left, btn.Top, btn.Width - 1, btn.Height - 1);
                            TextRenderer.DrawText(g, "Add Default Preset", _font, btn, Color.FromArgb(226, 226, 226),
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "qadd":
                        {
                            var btn = new Rectangle(xLabel + Px(2), y + Px(2), Px(120), Px(20));
                            using (var b = new SolidBrush(Color.FromArgb(96, 96, 96)))
                                g.FillRectangle(b, btn);
                            using (var p = new Pen(Color.FromArgb(120, 120, 120)))
                                g.DrawRectangle(p, btn.Left, btn.Top, btn.Width - 1, btn.Height - 1);
                            TextRenderer.DrawText(g, "Add Quality Level", _font, btn, Color.FromArgb(226, 226, 226),
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "qlevels":
                        {
                            string[] lv = { "Very Low", "Low", "Medium", "High", "Very High", "Ultra", "Default" };
                            int colX = _rPage.Right - Px(210);
                            for (int qi = 0; qi < lv.Length; qi++)
                            {
                                int ry = y + Px(4) + qi * Px(22);
                                TextRenderer.DrawText(g, lv[qi], _font,
                                    new Rectangle(xLabel + Px(24), ry, Px(120), Px(18)), TextColor,
                                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                                for (int c = 0; c < 5; c++)
                                {
                                    var box = new Rectangle(colX + c * Px(26), ry + Px(3), Px(13), Px(13));
                                    bool sel = (qi <= 2 && c == 0) || (qi == 3 && c == 1) || (qi == 4 && c == 2) || (qi == 5 && c == 3);
                                    using (var b = new SolidBrush(Color.FromArgb(46, 46, 46)))
                                        g.FillRectangle(b, box);
                                    using (var p = new Pen(Color.FromArgb(82, 82, 82)))
                                        g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                                    if (sel)
                                    {
                                        using (var p = new Pen(Color.FromArgb(96, 168, 96), Math.Max(1f, Px(1))))
                                        {
                                            g.DrawLine(p, box.Left + Px(3), box.Top + Px(6), box.Left + Px(6), box.Top + Px(9));
                                            g.DrawLine(p, box.Left + Px(6), box.Top + Px(9), box.Left + Px(10), box.Top + Px(3));
                                        }
                                    }
                                }
                            }
                        }
                        break;
                    case "emptylist":
                        {
                            var box = new Rectangle(xLabel, y + Px(2), _rPage.Width - Px(28), h - Px(6));
                            using (var b = new SolidBrush(Color.FromArgb(46, 46, 46)))
                                g.FillRectangle(b, box);
                            using (var p = new Pen(Color.FromArgb(72, 72, 72)))
                                g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                            TextRenderer.DrawText(g, "List is Empty", _font,
                                new Rectangle(box.Left + Px(12), box.Top, box.Width - Px(20), box.Height),
                                DimText,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            if (!string.IsNullOrEmpty(r.Link))
                            {
                                int rx = box.Right - Px(8);
                                string[] links = r.Link.Split('|');
                                for (int li = links.Length - 1; li >= 0; li--)
                                {
                                    int lw = TextRenderer.MeasureText(g, links[li], _font, new Size(10000, 100),
                                        TextFormatFlags.NoPadding).Width;
                                    rx -= lw;
                                    TextRenderer.DrawText(g, links[li], _font,
                                        new Rectangle(rx, box.Top, lw + Px(2), box.Height),
                                        Color.FromArgb(196, 196, 196),
                                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                                    rx -= Px(12);
                                }
                            }
                        }
                        break;
                    case "sublabel":
                        TextRenderer.DrawText(g, r.Label, _font,
                            new Rectangle(xLabel + Px(10), y, _rPage.Width - Px(30), h),
                            LabelColor,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        break;
                    case "dimlabel":
                        TextRenderer.DrawText(g, r.Label, _font,
                            new Rectangle(xLabel + Px(r.Indent), y, _rPage.Width - Px(30), h),
                            DimText,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        break;
                    case "note":
                        DrawInfoIcon(g, new Rectangle(xLabel, y + (h - Px(14)) / 2, Px(14), Px(14)));
                        TextRenderer.DrawText(g, r.Label, _font,
                            new Rectangle(xLabel + Px(22), y,
                                _rPage.Width - Px(40) - (r.Link != null ? Px(80) : 0), h),
                            DimText,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                        if (r.Link != null) DrawRightLink(g, r, xLabel);
                        break;
                    case "note2":
                        {
                            string[] lines = r.Label.Split('|');
                            DrawInfoIcon(g, new Rectangle(xLabel, y + Px(3), Px(14), Px(14)));
                            for (int li = 0; li < lines.Length; li++)
                                TextRenderer.DrawText(g, lines[li], _font,
                                    new Rectangle(xLabel + Px(22), y + Px(2) + li * Px(14), _rPage.Width - Px(40), Px(14)),
                                    DimText,
                                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                        }
                        break;
                    case "iconbar":
                        {
                            int barX = xLabel + Px(26);
                            var bar = new Rectangle(barX, y + Px(4), _rPage.Right - Px(14) - barX, Px(22));
                            using (var b = new SolidBrush(Color.FromArgb(49, 49, 49)))
                                g.FillRectangle(b, bar);
                            using (var p = new Pen(Color.FromArgb(88, 88, 88)))
                                g.DrawRectangle(p, bar.Left, bar.Top, bar.Width - 1, bar.Height - 1);
                            int segW = bar.Width / 3;
                            for (int si = 0; si < 3; si++)
                            {
                                _platRects[si] = new Rectangle(bar.Left + si * segW, bar.Top, segW, bar.Height);
                                if (CurrentCategory == "Player" && si == _playerPlat)
                                {
                                    using (var b = new SolidBrush(Color.FromArgb(62, 62, 62)))
                                        g.FillRectangle(b, _platRects[si]);
                                    using (var p = new Pen(Color.FromArgb(78, 128, 180), Math.Max(1f, Px(2))))
                                        g.DrawLine(p, _platRects[si].Left + Px(6), bar.Bottom - Px(1),
                                            _platRects[si].Right - Px(6), bar.Bottom - Px(1));
                                }
                                if (si > 0)
                                {
                                    using (var p = new Pen(Color.FromArgb(72, 72, 72)))
                                        g.DrawLine(p, bar.Left + si * segW, bar.Top, bar.Left + si * segW, bar.Bottom);
                                }
                            }
                            DrawMonitorIcon(g, new Rectangle(bar.Left + segW / 2 - Px(8), y + Px(7), Px(16), Px(16)),
                                Color.FromArgb(190, 190, 190));
                            DrawGridIcon(g, new Rectangle(bar.Left + segW + segW / 2 - Px(8), y + Px(7), Px(16), Px(16)),
                                Color.FromArgb(190, 190, 190));
                            Icons.Draw(g, IconKind.Globe,
                                new Rectangle(bar.Left + segW * 2 + segW / 2 - Px(8), y + Px(7), Px(16), Px(16)),
                                Color.FromArgb(190, 190, 190));
                        }
                        break;
                    case "warn":
                        DrawWarnIcon(g, new Rectangle(xLabel, y + (h - Px(14)) / 2, Px(14), Px(14)));
                        TextRenderer.DrawText(g, r.Label, _font,
                            new Rectangle(xLabel + Px(22), y, _rPage.Width - Px(40), h),
                            DimText,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                        break;
                    case "noteactions":
                        TextRenderer.DrawText(g, r.Label, _font,
                            new Rectangle(xLabel, y, _rPage.Width - Px(210), h),
                            DimText,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                        {
                            int clearW = TextRenderer.MeasureText(g, "Clear", _font, new Size(10000, 100), TextFormatFlags.NoPadding).Width;
                            int saveW = TextRenderer.MeasureText(g, "Save to asset...", _font, new Size(10000, 100), TextFormatFlags.NoPadding).Width;
                            int clearX = _rPage.Right - Px(14) - clearW;
                            int saveX = clearX - Px(18) - saveW;
                            TextRenderer.DrawText(g, "Save to asset...", _font,
                                new Rectangle(saveX, y, saveW + Px(4), h),
                                Color.FromArgb(200, 200, 200),
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            TextRenderer.DrawText(g, "Clear", _font,
                                new Rectangle(clearX, y, clearW + Px(4), h),
                                Color.FromArgb(200, 200, 200),
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "footnote":
                        TextRenderer.DrawText(g, r.Label, _font,
                            new Rectangle(xLabel, y, _rPage.Width - Px(28), h),
                            DimText,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        break;
                    case "shead":
                        {
                            using (var b = new SolidBrush(Color.FromArgb(64, 64, 64)))
                                g.FillRectangle(b, new Rectangle(_rPage.Left, y, _rPage.Width, h));
                            using (var p = new Pen(Color.FromArgb(46, 46, 46)))
                                g.DrawLine(p, _rPage.Left, y + h - Px(1), _rPage.Right, y + h - Px(1));
                            TextRenderer.DrawText(g, r.Label, _fontBold,
                                new Rectangle(xLabel, y, _rPage.Width - Px(28), h),
                                SectionColor,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "divider":
                        using (var p = new Pen(Color.FromArgb(94, 94, 94)))
                            g.DrawLine(p, xLabel, y + h / 2, _rPage.Right - Px(12), y + h / 2);
                        break;
                    case "infolabel":
                        {
                            int tw = TextRenderer.MeasureText(g, r.Label, _font, new Size(10000, 100),
                                TextFormatFlags.NoPadding).Width;
                            TextRenderer.DrawText(g, r.Label, _font,
                                new Rectangle(xLabel, y, _rPage.Width - Px(40), h),
                                LabelColor,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            DrawInfoOutline(g, new Rectangle(xLabel + tw + Px(7), y + (h - Px(11)) / 2,
                                Px(11), Px(11)));
                        }
                        break;
                    case "label":
                        TextRenderer.DrawText(g, r.Label, _font,
                            new Rectangle(xLabel, y, _rPage.Width - Px(28), h),
                            TextColor,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        break;
                    case "sbtn":
                        {
                            int tw = TextRenderer.MeasureText(g, r.Label, _font, new Size(10000, 100),
                                TextFormatFlags.NoPadding).Width;
                            var btn = new Rectangle(xLabel, y + Px(4), Math.Max(Px(62), tw + Px(18)), Px(20));
                            r.Field = btn;
                            using (var b = new SolidBrush(_hot == "act:" + i
                                ? Color.FromArgb(74, 74, 74) : Color.FromArgb(58, 58, 58)))
                                g.FillRectangle(b, btn);
                            using (var p = new Pen(Color.FromArgb(92, 92, 92)))
                                g.DrawRectangle(p, btn.Left, btn.Top, btn.Width - 1, btn.Height - 1);
                            TextRenderer.DrawText(g, r.Label, _font, btn, Color.FromArgb(222, 222, 222),
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "labelbtn":
                        {
                            int tw = TextRenderer.MeasureText(g, r.Label, _fontBold, new Size(10000, 100),
                                TextFormatFlags.NoPadding).Width;
                            TextRenderer.DrawText(g, r.Label, _fontBold,
                                new Rectangle(xLabel, y, tw + Px(4), h), Color.FromArgb(224, 224, 224),
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            int bw = TextRenderer.MeasureText(g, r.Value, _font, new Size(10000, 100),
                                TextFormatFlags.NoPadding).Width + Px(20);
                            var btn = new Rectangle(xLabel + tw + Px(12), y + (h - Px(20)) / 2, bw, Px(20));
                            r.Field = btn;
                            using (var b = new SolidBrush(_hot == "act:" + i
                                ? Color.FromArgb(86, 86, 86) : Color.FromArgb(74, 74, 74)))
                                g.FillRectangle(b, btn);
                            using (var p = new Pen(Color.FromArgb(104, 104, 104)))
                                g.DrawRectangle(p, btn.Left, btn.Top, btn.Width - 1, btn.Height - 1);
                            TextRenderer.DrawText(g, r.Value, _font, btn, Color.FromArgb(228, 228, 228),
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "linkline":
                        {
                            int tw = TextRenderer.MeasureText(g, r.Label, _font, new Size(10000, 100),
                                TextFormatFlags.NoPadding).Width;
                            r.LinkRect = new Rectangle(xLabel, y, tw + Px(16), h);
                            bool hot = _hot == "act:" + i;
                            Color lc = hot ? Color.FromArgb(152, 196, 246) : LinkBlue;
                            TextRenderer.DrawText(g, r.Label, _font,
                                new Rectangle(xLabel, y, tw + Px(2), h), lc,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            int ix = xLabel + tw + Px(5);
                            int iy = y + h / 2 - Px(5);
                            using (var p = new Pen(lc, Math.Max(1f, Px(1))))
                            {
                                g.DrawRectangle(p, ix, iy + Px(2), Px(8), Px(8));
                                g.DrawLine(p, ix + Px(3), iy + Px(6), ix + Px(8), iy + Px(1));
                                g.DrawLine(p, ix + Px(5), iy + Px(1), ix + Px(8), iy + Px(1));
                                g.DrawLine(p, ix + Px(8), iy + Px(1), ix + Px(8), iy + Px(4));
                            }
                        }
                        break;
                    case "para":
                        TextRenderer.DrawText(g, r.Label, _font,
                            new Rectangle(xLabel, y, _rPage.Width - Px(28), h),
                            DimText,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding
                            | TextFormatFlags.EndEllipsis);
                        break;
                    case "para3":
                        TextRenderer.DrawText(g, r.Label, _font,
                            new Rectangle(xLabel, y + Px(2), _rPage.Width - Px(28), h - Px(4)),
                            DimText,
                            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding
                            | TextFormatFlags.WordBreak);
                        break;
                    case "importbtn":
                        {
                            var btn = new Rectangle(xLabel, y + Px(3),
                                _rPage.Right - Px(12) - xLabel, Px(22));
                            r.Field = btn;
                            using (var b = new SolidBrush(_hot == "act:" + i
                                ? Color.FromArgb(88, 88, 88) : Color.FromArgb(62, 62, 62)))
                                g.FillRectangle(b, btn);
                            using (var p = new Pen(Color.FromArgb(118, 118, 118)))
                                g.DrawRectangle(p, btn.Left, btn.Top, btn.Width - 1, btn.Height - 1);
                            TextRenderer.DrawText(g, r.Label, _font, btn, Color.FromArgb(226, 226, 226),
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "leftcheck":
                        {
                            var box = new Rectangle(xLabel, y + (h - Px(13)) / 2, Px(13), Px(13));
                            r.Field = box;
                            DrawCheckbox(g, box, GetCheck(r), _hot == "ctl:" + i);
                            TextRenderer.DrawText(g, r.Label, _font,
                                new Rectangle(box.Right + Px(7), y, _rPage.Width - Px(40), h),
                                TextColor,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "notebox":
                    case "noteboxbig":
                        {
                            var box = new Rectangle(xLabel, y + Px(2),
                                _rPage.Right - Px(12) - xLabel, h - Px(6));
                            using (var b = new SolidBrush(Color.FromArgb(64, 64, 64)))
                                g.FillRectangle(b, box);
                            using (var p = new Pen(Color.FromArgb(78, 78, 78)))
                                g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);

                            int cy = box.Top + box.Height / 2;
                            var dot = new Rectangle(box.Left + Px(12), cy - Px(9), Px(19), Px(16));
                            using (var path = new System.Drawing.Drawing2D.GraphicsPath())
                            {
                                int rad = Px(5);
                                path.AddArc(dot.Left, dot.Top, rad, rad, 180, 90);
                                path.AddArc(dot.Right - rad, dot.Top, rad, rad, 270, 90);
                                path.AddArc(dot.Right - rad, dot.Bottom - rad, rad, rad, 0, 90);
                                path.AddArc(dot.Left, dot.Bottom - rad, rad, rad, 90, 90);
                                path.CloseFigure();
                                using (var b = new SolidBrush(Color.FromArgb(238, 238, 238)))
                                {
                                    g.FillPath(b, path);
                                    g.FillPolygon(b, new[]
                                    {
                                        new PointF(dot.Left + Px(4), dot.Bottom - Px(1)),
                                        new PointF(dot.Left + Px(10), dot.Bottom - Px(1)),
                                        new PointF(dot.Left + Px(4), dot.Bottom + Px(4))
                                    });
                                }
                            }
                            using (var f = new Font("Segoe UI", 8f, FontStyle.Bold))
                            using (var b = new SolidBrush(Color.FromArgb(48, 48, 48)))
                            {
                                var fmt = new StringFormat
                                {
                                    Alignment = StringAlignment.Center,
                                    LineAlignment = StringAlignment.Center
                                };
                                g.DrawString("!", f, b,
                                    new RectangleF(dot.X, dot.Y, dot.Width, dot.Height), fmt);
                            }

                            string[] lines = (r.Label ?? "").Split('|');
                            TextRenderer.DrawText(g, string.Join(" ", lines), _font,
                                new Rectangle(box.Left + Px(34), box.Top + Px(4),
                                    box.Width - Px(44), box.Height - Px(8)),
                                DimText,
                                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding
                                | TextFormatFlags.WordBreak);
                        }
                        break;
                    case "stacked":
                        TextRenderer.DrawText(g, r.Label, _font,
                            new Rectangle(xLabel, y + Px(3), _rPage.Width - Px(28), Px(16)),
                            TextColor,
                            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding);
                        r.Field = new Rectangle(xLabel, y + Px(21),
                            _rPage.Right - Px(12) - xLabel, Px(17));
                        DrawDropdown(g, r, _hot == "ctl:" + i);
                        break;
                    case "tagsect":
                        {
                            int tx = xLabel + Px(2);
                            int ty = y + h / 2;
                            using (var b = new SolidBrush(Color.FromArgb(172, 172, 172)))
                                g.FillPolygon(b, new[]
                                {
                                    new PointF(tx, ty - Px(2)), new PointF(tx + Px(7), ty - Px(2)),
                                    new PointF(tx + Px(7) / 2f, ty + Px(2))
                                });
                            TextRenderer.DrawText(g, r.Label, _fontBold,
                                new Rectangle(xLabel + Px(14), y, _rPage.Width - Px(96), h),
                                Color.FromArgb(198, 198, 198),
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            var plus = new Rectangle(_rPage.Right - Px(46), y + (h - Px(15)) / 2, Px(15), Px(15));
                            var minus = new Rectangle(_rPage.Right - Px(24), y + (h - Px(15)) / 2, Px(15), Px(15));
                            r.Field = plus;
                            r.LinkRect = minus;
                            DrawTagPlus(g, plus, true);
                            DrawTagPlus(g, minus, false);
                        }
                        break;
                    case "tagbox":
                        {
                            var box = new Rectangle(xLabel, y + Px(1),
                                _rPage.Right - Px(12) - xLabel, h - Px(4));
                            using (var b = new SolidBrush(Color.FromArgb(65, 65, 65)))
                                g.FillRectangle(b, box);
                            TextRenderer.DrawText(g, r.Label, _font,
                                new Rectangle(box.Left + Px(8), box.Top, box.Width - Px(16), box.Height),
                                DimText,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "tagsort":
                        {
                            var rbox = new Rectangle(xLabel + Px(2), y + (h - Px(12)) / 2, Px(12), Px(12));
                            using (var b = new SolidBrush(Color.FromArgb(52, 52, 52)))
                                g.FillRectangle(b, rbox);
                            using (var p = new Pen(Color.FromArgb(88, 88, 88)))
                                g.DrawRectangle(p, rbox.Left, rbox.Top, rbox.Width - 1, rbox.Height - 1);
                            using (var p = new Pen(Color.FromArgb(130, 130, 130)))
                                g.DrawLine(p, rbox.Left + Px(2), rbox.Top + rbox.Height / 2,
                                    rbox.Right - Px(2), rbox.Top + rbox.Height / 2);
                            TextRenderer.DrawText(g, r.Label, _font,
                                new Rectangle(rbox.Right + Px(6), y, Px(200), h),
                                DimText,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            r.Field = new Rectangle(xValue, y + (h - Px(17)) / 2,
                                _rPage.Right - Px(12) - xValue, Px(17));
                            bool editing = r == _editRow;
                            using (var b = new SolidBrush(FieldBg))
                                g.FillRectangle(b, r.Field);
                            using (var p = new Pen(editing ? HoverBorder : FieldBorder))
                                g.DrawRectangle(p, r.Field.Left, r.Field.Top, r.Field.Width - 1, r.Field.Height - 1);
                            TextRenderer.DrawText(g, editing ? _editText : r.Value, _font,
                                new Rectangle(r.Field.Left + Px(6), r.Field.Top, r.Field.Width - Px(12), r.Field.Height),
                                editing ? Color.White : FieldText,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                        break;
                    case "layerrow":
                        {
                            bool filled = !string.IsNullOrEmpty(r.Value);
                            using (var b = new SolidBrush(Color.FromArgb(63, 63, 63)))
                                g.FillRectangle(b, new Rectangle(xLabel - Px(6), y, xValue - xLabel + Px(1), h));
                            using (var p = new Pen(Color.FromArgb(65, 65, 65)))
                                g.DrawLine(p, xLabel - Px(6), y, _rPage.Right - Px(12), y);
                            TextRenderer.DrawText(g, r.Label, _font,
                                new Rectangle(xLabel, y, xValue - xLabel - Px(10), h),
                                Color.FromArgb(150, 150, 150),
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding
                                | TextFormatFlags.EndEllipsis);
                            r.Field = new Rectangle(xValue, y + Px(1),
                                _rPage.Right - Px(12) - xValue, h - Px(2));
                            using (var b = new SolidBrush(filled
                                ? Color.FromArgb(54, 54, 54) : Color.FromArgb(42, 42, 42)))
                                g.FillRectangle(b, r.Field);
                            using (var p = new Pen(Color.FromArgb(50, 50, 50)))
                                g.DrawRectangle(p, r.Field.Left, r.Field.Top, r.Field.Width - 1, r.Field.Height - 1);
                            if (filled || r == _editRow)
                                TextRenderer.DrawText(g, r == _editRow ? _editText : r.Value, _font,
                                    new Rectangle(r.Field.Left + Px(5), r.Field.Top,
                                        r.Field.Width - Px(10), r.Field.Height),
                                    r == _editRow ? Color.White : FieldText,
                                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding
                                    | TextFormatFlags.EndEllipsis);
                        }
                        break;
                    default:
                        PaintControlRow(g, r, i, xLabel, fieldH);
                        if (r.Link != null) DrawRightLink(g, r, xLabel);
                        break;
                }
                y += h;
            }

            g.Restore(state);

            PaintScrollbar(g);
            if (_openDrop != null) PaintPopup(g);
        }

        private void PaintControlRow(Graphics g, Row r, int index, int xLabel, int fieldH)
        {
            TextRenderer.DrawText(g, r.Label, _font,
                new Rectangle(xLabel + Px(r.Indent), r.Rect.Top,
                    Math.Max(Px(40), r.Field.Left - xLabel - Px(8) - Px(r.Indent)), r.Rect.Height),
                r.Dim ? DimText : LabelColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

            bool hot = _hot == "ctl:" + index;

            switch (r.Control)
            {
                case "check":
                    DrawCheckbox(g, r.Field, GetCheck(r), hot);
                    break;
                case "text":
                    DrawTextField(g, r, hot);
                    break;
                case "dropdown":
                    DrawDropdown(g, r, hot);
                    break;
                case "slider":
                    DrawSlider(g, r, hot);
                    break;
                case "object":
                case "objectfull":
                    DrawObjectField(g, r, hot);
                    break;
                case "axis":
                    DrawAxisField(g, r, hot);
                    break;
                case "vec3":
                    DrawVecField(g, r, hot, 3);
                    break;
                case "vec2":
                    DrawVecField(g, r, hot, 2);
                    break;
                case "unitval":
                    DrawUnitValue(g, r, hot);
                    break;
                case "color":
                    DrawColorField(g, r, hot);
                    break;
            }

            if (r.Arrow)
            {
                int ax = r.Rect.Right - Px(22);
                int ay = r.Rect.Top + r.Rect.Height / 2;
                using (var p = new Pen(Color.FromArgb(190, 190, 190), Math.Max(1f, Px(1))))
                {
                    g.DrawLine(p, ax - Px(3), ay - Px(2), ax, ay + Px(2));
                    g.DrawLine(p, ax, ay + Px(2), ax + Px(3), ay - Px(2));
                }
            }
        }

        private void DrawVecField(Graphics g, Row r, bool hot, int count)
        {
            string[] vals = (r.Value ?? "0|0|0").Split('|');
            string[] axis = { "X", "Y", "Z" };
            int seg = r.Field.Width / count;
            for (int i = 0; i < count; i++)
            {
                int left = r.Field.Left + i * seg;
                TextRenderer.DrawText(g, axis[i], _font,
                    new Rectangle(left, r.Field.Top, Px(14), r.Field.Height),
                    LabelColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                var box = new Rectangle(left + Px(16), r.Field.Top,
                    Math.Min(Px(82), Math.Max(Px(50), seg - Px(28))), r.Field.Height);
                using (var b = new SolidBrush(FieldBg))
                    g.FillRectangle(b, box);
                using (var p = new Pen(hot ? HoverBorder : FieldBorder))
                    g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                TextRenderer.DrawText(g, i < vals.Length ? vals[i] : "0", _font,
                    new Rectangle(box.Left + Px(6), box.Top, box.Width - Px(12), box.Height),
                    FieldText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        private void DrawUnitValue(Graphics g, Row r, bool hot)
        {
            var box = new Rectangle(r.Field.Left + Px(8), r.Field.Top, Px(56), r.Field.Height);
            using (var b = new SolidBrush(FieldBg))
                g.FillRectangle(b, box);
            using (var p = new Pen(hot ? HoverBorder : FieldBorder))
                g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);

            int lx = box.Left + Px(5);
            int ly = box.Top + Px(5);
            using (var p = new Pen(Color.FromArgb(130, 130, 130)))
            {
                g.DrawRectangle(p, lx, ly + Px(2), Px(6), Px(5));
                g.DrawArc(p, lx, ly - Px(2), Px(6), Px(7), 180, 180);
            }
            TextRenderer.DrawText(g, r.Value ?? "", _font,
                new Rectangle(box.Left + Px(16), box.Top, box.Width - Px(18), box.Height),
                FieldText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            if (!string.IsNullOrEmpty(r.Link))
                TextRenderer.DrawText(g, r.Link, _font,
                    new Rectangle(_rPage.Right - Px(66), box.Top, Px(50), box.Height),
                    DimText,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private void PaintMemoryTabs(Graphics g)
        {
            PaintTabBar(g, new[] { "Editor", "Players" }, _memTab, _memTabRects);
        }

        private void PaintPhysics2DTabs(Graphics g)
        {
            PaintTabBar(g, new[] { "General Settings", "Layer Collision Matrix" }, _p2dTab, _p2dTabRects);
        }

        private void PaintTabBar(Graphics g, string[] names, int active, Rectangle[] rects)
        {
            int x0 = _rPage.Left + Px(14);
            int x1 = _rPage.Right - Px(14);
            int y = _rPage.Top + Px(38);
            int h = Px(22);
            int w = (x1 - x0) / names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                var rect = new Rectangle(x0 + i * w, y, w, h);
                rects[i] = rect;
                TextRenderer.DrawText(g, names[i], _font,
                    new Rectangle(rect.Left, rect.Top, rect.Width, rect.Height - Px(3)),
                    i == active ? Color.FromArgb(232, 232, 232) : DimText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                if (i == active)
                {
                    int tw = TextRenderer.MeasureText(g, names[i], _font, new Size(10000, 100),
                        TextFormatFlags.NoPadding).Width;
                    int cx = rect.Left + (rect.Width - tw) / 2;
                    using (var p = new Pen(Color.FromArgb(226, 226, 226), Math.Max(1f, Px(2))))
                        g.DrawLine(p, cx - Px(6), rect.Bottom - Px(1), cx + tw + Px(6), rect.Bottom - Px(1));
                }
            }
            using (var p = new Pen(Color.FromArgb(78, 78, 78)))
                g.DrawLine(p, x0, y + h - Px(1), x1, y + h - Px(1));
        }

        private void PaintRegistry(Graphics g, Rectangle panel, int xLabel)
        {
            using (var b = new SolidBrush(Color.FromArgb(52, 52, 52)))
                g.FillRectangle(b, panel);
            using (var p = new Pen(Color.FromArgb(80, 80, 80)))
                g.DrawRectangle(p, panel.Left, panel.Top, panel.Width - 1, panel.Height - 1);

            var tabR = new Rectangle(panel.Left, panel.Top, Px(160), Px(22));
            using (var b = new SolidBrush(Color.FromArgb(60, 60, 60)))
                g.FillRectangle(b, tabR);
            TextRenderer.DrawText(g, "New Scoped Registry", _font,
                new Rectangle(tabR.Left + Px(8), tabR.Top, tabR.Width - Px(10), tabR.Height),
                Color.FromArgb(224, 224, 224),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            using (var p = new Pen(Color.FromArgb(226, 226, 226), Math.Max(1f, Px(2))))
                g.DrawLine(p, tabR.Left, tabR.Bottom - Px(1), tabR.Right, tabR.Bottom - Px(1));

            int left = panel.Left + Px(12);
            int top = panel.Top + Px(34);
            int fieldLeft = panel.Left + Px(96);
            int fieldRight = panel.Right - Px(42);
            string[] labels = { "Name", "URL" };
            for (int i = 0; i < 2; i++)
            {
                int rowY = top + i * Px(26);
                TextRenderer.DrawText(g, labels[i], _font,
                    new Rectangle(left, rowY, Px(76), Px(17)),
                    LabelColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                var field = new Rectangle(fieldLeft, rowY, fieldRight - fieldLeft, Px(17));
                using (var b = new SolidBrush(FieldBg))
                    g.FillRectangle(b, field);
                using (var p = new Pen(FieldBorder))
                    g.DrawRectangle(p, field.Left, field.Top, field.Width - 1, field.Height - 1);

                var plus = new Rectangle(panel.Right - Px(30), rowY, Px(17), Px(17));
                using (var b = new SolidBrush(Color.FromArgb(58, 58, 58)))
                    g.FillRectangle(b, plus);
                using (var p = new Pen(FieldBorder))
                    g.DrawRectangle(p, plus.Left, plus.Top, plus.Width - 1, plus.Height - 1);
                TextRenderer.DrawText(g, i == 0 ? "+" : "−", _font, plus, LabelColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            var list = new Rectangle(panel.Left + Px(10), top + Px(58),
                panel.Width - Px(20), panel.Height - Px(58) - Px(38));
            using (var b = new SolidBrush(Color.FromArgb(44, 44, 44)))
                g.FillRectangle(b, list);
            using (var p = new Pen(Color.FromArgb(72, 72, 72)))
                g.DrawRectangle(p, list.Left, list.Top, list.Width - 1, list.Height - 1);

            int by = panel.Bottom - Px(28);
            var cancel = new Rectangle(panel.Right - Px(136), by, Px(60), Px(20));
            var save = new Rectangle(panel.Right - Px(70), by, Px(60), Px(20));
            using (var b = new SolidBrush(Color.FromArgb(58, 58, 58)))
            {
                g.FillRectangle(b, cancel);
                g.FillRectangle(b, save);
            }
            using (var p = new Pen(FieldBorder))
            {
                g.DrawRectangle(p, cancel.Left, cancel.Top, cancel.Width - 1, cancel.Height - 1);
                g.DrawRectangle(p, save.Left, save.Top, save.Width - 1, save.Height - 1);
            }
            TextRenderer.DrawText(g, "Cancel", _font, cancel, LabelColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "Save", _font, save, LabelColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private void PaintMatrix(Graphics g, int xLabel, int y, int h, int layerCount, bool allChecked)
        {
            string[] allLayers =
            {
                "Default", "TransparentFX", "Ignore Raycast", "Water",
                "UI", "Layer 5", "Layer 6", "Layer 7"
            };
            string[] layers = new string[layerCount];
            Array.Copy(allLayers, layers, Math.Min(layerCount, allLayers.Length));
            int cell = Px(18);
            int gridLeft = xLabel + Px(150);
            int gridTop = y + Px(78);
            using (var f = new Font("Segoe UI", 7.5f))
            using (var b = new SolidBrush(DimText))
            {
                for (int c = 0; c < layers.Length; c++)
                {
                    var st = g.Save();
                    g.TranslateTransform(gridLeft + c * cell + cell / 2 + Px(4), gridTop - Px(6));
                    g.RotateTransform(-90);
                    g.DrawString(layers[c], f, b, new RectangleF(Px(2), -Px(8), Px(76), Px(14)));
                    g.Restore(st);
                }
                for (int rw = 0; rw < layers.Length; rw++)
                {
                    TextRenderer.DrawText(g, layers[rw], _font,
                        new Rectangle(xLabel, gridTop + rw * cell, Px(142), cell),
                        LabelColor,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            }

            for (int rw = 0; rw < layers.Length; rw++)
            {
                for (int c = 0; c < layers.Length; c++)
                {
                    var box = new Rectangle(gridLeft + c * cell, gridTop + rw * cell, Px(13), Px(13));
                    using (var b = new SolidBrush(FieldBg))
                        g.FillRectangle(b, box);
                    using (var p = new Pen(Color.FromArgb(96, 96, 96)))
                        g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                    if (allChecked || c == rw)
                    {
                        using (var p = new Pen(Color.FromArgb(210, 210, 210), Math.Max(1f, Px(1))))
                        {
                            g.DrawLine(p, box.Left + Px(3), box.Top + Px(6), box.Left + Px(6), box.Top + Px(9));
                            g.DrawLine(p, box.Left + Px(6), box.Top + Px(9), box.Left + Px(10), box.Top + Px(3));
                        }
                    }
                }
            }
        }

        private void PaintTemplatesPanel(Graphics g, int xLabel, int y)
        {
            string[] names = { "Default", "PWA", "Minimal" };
            int cw = Px(100), ch = Px(74), gap = Px(10);
            for (int i = 0; i < names.Length; i++)
            {
                var card = new Rectangle(xLabel + i * (cw + gap), y + Px(2), cw, ch);
                using (var b = new SolidBrush(Color.FromArgb(52, 52, 52)))
                    g.FillRectangle(b, card);
                using (var p = new Pen(i == 0 ? Color.FromArgb(78, 128, 180) : Color.FromArgb(82, 82, 82),
                    Math.Max(1f, Px(i == 0 ? 2 : 1))))
                    g.DrawRectangle(p, card.Left, card.Top, card.Width - 1, card.Height - 1);

                var shot = new Rectangle(card.Left + Px(22), card.Top + Px(8), card.Width - Px(44), Px(40));
                using (var b = new SolidBrush(Color.FromArgb(40, 40, 40)))
                    g.FillRectangle(b, shot);
                using (var p = new Pen(Color.FromArgb(96, 96, 96)))
                {
                    if (i == 0)
                        g.DrawRectangle(p, shot.Left + Px(16), shot.Top + Px(10), Px(24), Px(18));
                    else if (i == 1)
                        g.DrawEllipse(p, shot.Left + Px(18), shot.Top + Px(8), Px(22), Px(22));
                    else
                    {
                        g.DrawLine(p, shot.Left + Px(10), shot.Top + Px(12), shot.Right - Px(10), shot.Top + Px(12));
                        g.DrawLine(p, shot.Left + Px(10), shot.Top + Px(22), shot.Right - Px(18), shot.Top + Px(22));
                        g.DrawLine(p, shot.Left + Px(10), shot.Top + Px(32), shot.Right - Px(24), shot.Top + Px(32));
                    }
                }
                TextRenderer.DrawText(g, names[i], _font,
                    new Rectangle(card.Left, card.Bottom - Px(22), card.Width, Px(18)),
                    LabelColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            int bx = xLabel + 3 * (cw + gap) + Px(8);
            string[] btns = { "Custom", "Copy Template...", "Browse..." };
            for (int i = 0; i < btns.Length; i++)
            {
                int bw = Px(110);
                var btn = new Rectangle(bx, y + Px(2) + i * Px(25), bw, Px(20));
                using (var b = new SolidBrush(Color.FromArgb(64, 64, 64)))
                    g.FillRectangle(b, btn);
                using (var p = new Pen(Color.FromArgb(86, 86, 86)))
                    g.DrawRectangle(p, btn.Left, btn.Top, btn.Width - 1, btn.Height - 1);
                TextRenderer.DrawText(g, btns[i], _font,
                    new Rectangle(btn.Left + Px(8), btn.Top, btn.Width - Px(12), btn.Height),
                    Color.FromArgb(205, 205, 205),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        private void PaintLogTable(Graphics g, int xLabel, int y)
        {
            string[] types = { "Error", "Assert", "Warning", "Log", "Exception" };
            string[] cols = { "None", "ScriptOnly", "Full" };
            int[] selected = { 1, 1, 2, 1, 1 };

            TextRenderer.DrawText(g, "Log Type", _font, new Rectangle(xLabel, y, Px(100), Px(18)),
                LabelColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            int colRight = _rPage.Right - Px(30);
            int colW = Px(72);
            for (int c = 0; c < cols.Length; c++)
            {
                int cx = colRight - (cols.Length - c) * colW;
                TextRenderer.DrawText(g, cols[c], _font, new Rectangle(cx, y, colW, Px(18)),
                    LabelColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            for (int rw = 0; rw < types.Length; rw++)
            {
                int ry = y + Px(20) + rw * Px(20);
                TextRenderer.DrawText(g, types[rw], _font, new Rectangle(xLabel + Px(20), ry, Px(90), Px(17)),
                    TextColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                for (int c = 0; c < cols.Length; c++)
                {
                    int cx = colRight - (cols.Length - c) * colW;
                    var box = new Rectangle(cx, ry + Px(3), Px(13), Px(13));
                    using (var b = new SolidBrush(FieldBg))
                        g.FillRectangle(b, box);
                    using (var p = new Pen(Color.FromArgb(96, 96, 96)))
                        g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                    if (selected[rw] == c)
                    {
                        using (var p = new Pen(Color.FromArgb(214, 214, 214), Math.Max(1f, Px(1))))
                        {
                            g.DrawLine(p, box.Left + Px(3), box.Top + Px(6), box.Left + Px(6), box.Top + Px(9));
                            g.DrawLine(p, box.Left + Px(6), box.Top + Px(9), box.Left + Px(10), box.Top + Px(3));
                        }
                    }
                }
            }
        }

        private void PaintMatrixButtons(Graphics g, int xLabel, int y, int h)
        {
            string[] names = { "Disable All", "Enable All" };
            int x = xLabel;
            for (int i = 0; i < 2; i++)
            {
                int w = TextRenderer.MeasureText(g, names[i], _font, new Size(10000, 100),
                    TextFormatFlags.NoPadding).Width + Px(16);
                var r = new Rectangle(x, y + Px(3), w, Px(20));
                using (var b = new SolidBrush(Color.FromArgb(58, 58, 58)))
                    g.FillRectangle(b, r);
                using (var p = new Pen(FieldBorder))
                    g.DrawRectangle(p, r.Left, r.Top, r.Width - 1, r.Height - 1);
                TextRenderer.DrawText(g, names[i], _font, r, LabelColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                x += w + Px(8);
            }
        }

        private void DrawColorField(Graphics g, Row r, bool hot)
        {
            int argb;
            if (!int.TryParse(r.Value, out argb)) argb = Color.Black.ToArgb();
            var box = new Rectangle(r.Field.Left, r.Field.Top,
                Math.Min(Px(170), r.Field.Width), r.Field.Height);
            using (var b = new SolidBrush(Color.FromArgb(argb)))
                g.FillRectangle(b, box);
            using (var p = new Pen(hot ? HoverBorder : Color.FromArgb(110, 110, 110)))
                g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
        }

        private void PaintIconPanel(Graphics g, Rectangle area)
        {
            using (var b = new SolidBrush(Color.FromArgb(48, 48, 48)))
                g.FillRectangle(b, area);
            using (var p = new Pen(Color.FromArgb(72, 72, 72)))
                g.DrawRectangle(p, area.Left, area.Top, area.Width - 1, area.Height - 1);

            string[] sizes = { "512x512", "256x256", "128x128", "64x64", "48x48", "32x32", "16x16" };
            int yy = area.Top + Px(10);
            for (int i = 0; i < sizes.Length; i++)
            {
                TextRenderer.DrawText(g, sizes[i], _font,
                    new Rectangle(area.Left + Px(10), yy, Px(64), Px(18)),
                    DimText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                int cellW = Math.Max(Px(16), Px(40) - i * Px(4));
                var cell = new Rectangle(area.Left + Px(120) - cellW / 2, yy + (Px(18) - cellW) / 2, cellW, cellW);
                using (var b = new SolidBrush(Color.FromArgb(58, 58, 58)))
                    g.FillRectangle(b, cell);
                using (var p = new Pen(Color.FromArgb(88, 88, 88)))
                    g.DrawRectangle(p, cell.Left, cell.Top, cell.Width - 1, cell.Height - 1);
                yy += Px(20);
            }
        }

        private void DrawWarnIcon(Graphics g, Rectangle r)
        {
            using (var b = new SolidBrush(Color.FromArgb(232, 190, 60)))
            {
                var pts = new[]
                {
                    new PointF(r.Left + r.Width / 2f, r.Top),
                    new PointF(r.Right, r.Bottom),
                    new PointF(r.Left, r.Bottom)
                };
                g.FillPolygon(b, pts);
            }
            using (var f = new Font("Segoe UI", 7f, FontStyle.Bold))
            using (var b = new SolidBrush(Color.FromArgb(40, 40, 40)))
            {
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString("!", f, b, new RectangleF(r.Left, r.Top + Px(2), r.Width, r.Height - Px(2)), sf);
            }
        }

        private void DrawAxisField(Graphics g, Row r, bool hot)
        {
            int seg = r.Field.Width / 3;
            string[] axis = { "X", "Y", "Z" };
            string[] vals = { "0", "0", "1" };
            for (int i = 0; i < 3; i++)
            {
                int left = r.Field.Left + i * seg;
                TextRenderer.DrawText(g, axis[i], _font,
                    new Rectangle(left, r.Field.Top, Px(14), r.Field.Height),
                    LabelColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                var box = new Rectangle(left + Px(16), r.Field.Top,
                    Math.Min(Px(70), Math.Max(Px(40), seg - Px(28))), r.Field.Height);
                using (var b = new SolidBrush(FieldBg))
                    g.FillRectangle(b, box);
                using (var p = new Pen(hot ? HoverBorder : FieldBorder))
                    g.DrawRectangle(p, box.Left, box.Top, box.Width - 1, box.Height - 1);
                TextRenderer.DrawText(g, vals[i], _font,
                    new Rectangle(box.Left + Px(6), box.Top, box.Width - Px(12), box.Height),
                    FieldText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        private void DrawTextField(Graphics g, Row r, bool hot)
        {
            bool editing = r == _editRow;
            using (var b = new SolidBrush(FieldBg))
                g.FillRectangle(b, r.Field);
            using (var p = new Pen(editing ? HoverBorder : (hot ? Color.FromArgb(90, 90, 90) : FieldBorder)))
                g.DrawRectangle(p, r.Field.Left, r.Field.Top, r.Field.Width - 1, r.Field.Height - 1);

            string text = editing ? _editText : r.Value;
            var textRect = new Rectangle(r.Field.Left + Px(6), r.Field.Top, r.Field.Width - Px(12), r.Field.Height);
            TextRenderer.DrawText(g, text, _font, textRect,
                editing ? Color.White : FieldText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

            if (editing)
            {
                int tw = TextRenderer.MeasureText(g, text, _font, new Size(10000, r.Field.Height), TextFormatFlags.NoPadding).Width;
                int cx = r.Field.Left + Px(6) + tw + 1;
                using (var p = new Pen(Color.White))
                    g.DrawLine(p, cx, r.Field.Top + Px(3), cx, r.Field.Bottom - Px(3));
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
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

            if (r.Options != null && r.Options.Length > 0)
            {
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

            if (r.Trail != null)
            {
                var tb = new Rectangle(r.Field.Right + Px(6), r.Field.Top, Px(64), r.Field.Height);
                using (var b = new SolidBrush(FieldBg))
                    g.FillRectangle(b, tb);
                using (var p = new Pen(FieldBorder))
                    g.DrawRectangle(p, tb.Left, tb.Top, tb.Width - 1, tb.Height - 1);
                TextRenderer.DrawText(g, r.Trail, _font,
                    new Rectangle(tb.Left + Px(6), tb.Top, tb.Width - Px(12), tb.Height),
                    FieldText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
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

        private void DrawSlider(Graphics g, Row r, bool hot)
        {
            int left = r.Field.Left + Px(8);
            int right = r.Field.Right - Px(54);
            int cy = r.Field.Top + r.Field.Height / 2;
            float v;
            if (!_sliders.TryGetValue(r.Key, out v)) v = 0f;

            using (var p = new Pen(Color.FromArgb(120, 120, 120), Math.Max(1f, Px(1))))
                g.DrawLine(p, left, cy, right, cy);

            float maxV = r.Max > 0f ? r.Max : 100f;
            float frac = Math.Max(0f, Math.Min(1f, v / maxV));
            float tx = left + (right - left) * frac;
            using (var b = new SolidBrush(Color.FromArgb(198, 198, 198)))
                g.FillEllipse(b, tx - Px(5), cy - Px(5), Px(10), Px(10));

            TextRenderer.DrawText(g, ((int)Math.Round(v)).ToString(), _font,
                new Rectangle(r.Field.Right - Px(48), r.Field.Top, Px(40), r.Field.Height),
                FieldText,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private void DrawObjectField(Graphics g, Row r, bool hot)
        {
            using (var b = new SolidBrush(FieldBg))
                g.FillRectangle(b, r.Field);
            using (var p = new Pen(hot ? HoverBorder : FieldBorder))
                g.DrawRectangle(p, r.Field.Left, r.Field.Top, r.Field.Width - 1, r.Field.Height - 1);

            // 小四角星
            float sx = r.Field.Left + Px(9);
            float sy = r.Field.Top + r.Field.Height / 2f;
            using (var p = new Pen(Color.FromArgb(170, 170, 170), Math.Max(1f, Px(1))))
            {
                g.DrawLine(p, sx - Px(4), sy, sx + Px(4), sy);
                g.DrawLine(p, sx, sy - Px(4), sx, sy + Px(4));
                g.DrawLine(p, sx - Px(3), sy - Px(3), sx + Px(3), sy + Px(3));
                g.DrawLine(p, sx + Px(3), sy - Px(3), sx - Px(3), sy + Px(3));
            }

            string objText = string.IsNullOrEmpty(r.Value) ? "None (Scene Asset)" : r.Value;
            TextRenderer.DrawText(g, objText, _font,
                new Rectangle(r.Field.Left + Px(18), r.Field.Top, r.Field.Width - Px(44), r.Field.Height),
                FieldText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

            // 右侧圆形定位按钮
            int cx = r.Field.Right - Px(16);
            int cy = r.Field.Top + r.Field.Height / 2;
            using (var p = new Pen(Color.FromArgb(150, 150, 150)))
                g.DrawEllipse(p, cx - Px(5), cy - Px(5), Px(10), Px(10));
            using (var b = new SolidBrush(Color.FromArgb(150, 150, 150)))
                g.FillEllipse(b, cx - Px(2), cy - Px(2), Px(4), Px(4));
        }

        private void DrawRightLink(Graphics g, Row r, int xLabel)
        {
            string link = r.Link ?? "Learn more…";
            int tw = TextRenderer.MeasureText(g, link, _font, new Size(10000, 100), TextFormatFlags.NoPadding).Width;
            int x = _rPage.Right - Px(14) - tw;
            int y = r.Kind == "section" ? r.Rect.Top + Px(4) : r.Rect.Top;
            r.LinkRect = new Rectangle(x, y, tw + Px(6), r.Kind == "section" ? Px(20) : r.Rect.Height);
            TextRenderer.DrawText(g, link, _font,
                new Rectangle(x, y, tw + Px(4), r.LinkRect.Height),
                _hot == "link:" + _rows.IndexOf(r) ? Color.FromArgb(150, 195, 245) : LinkBlue,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private void PaintBurstTabs(Graphics g)
        {
            int x0 = _rPage.Left + Px(14);
            int x1 = _rPage.Right - Px(14);
            int y = _rPage.Top + Px(38);
            int h = Px(22);
            int w = Math.Max(Px(40), (x1 - x0) / 3);

            var iconRects = new Rectangle[3];
            for (int i = 0; i < 3; i++)
                iconRects[i] = new Rectangle(x0 + i * w + (w - Px(18)) / 2, y + (h - Px(18)) / 2, Px(18), Px(18));

            using (var p = new Pen(Color.FromArgb(70, 70, 70)))
            {
                g.DrawLine(p, x0, y, x0 + w * 3, y);
                g.DrawLine(p, x0, y + h - 1, x0 + w * 3, y + h - 1);
                for (int i = 0; i <= 3; i++)
                    g.DrawLine(p, x0 + i * w, y, x0 + i * w, y + h - 1);
            }

            DrawMonitorIcon(g, iconRects[0], Color.FromArgb(188, 188, 188));
            DrawGridIcon(g, iconRects[1], Color.FromArgb(188, 188, 188));
            Icons.Draw(g, IconKind.Globe, iconRects[2], Color.FromArgb(188, 188, 188));
        }

        private static void DrawMonitorIcon(Graphics g, Rectangle r, Color color)
        {
            using (var p = new Pen(color, Math.Max(1f, r.Width / 16f)))
            {
                var screen = new Rectangle(r.Left + r.Width / 6, r.Top + r.Height / 5, r.Width * 2 / 3, r.Height / 2);
                g.DrawRectangle(p, screen);
                g.DrawLine(p, r.Left + r.Width / 2, screen.Bottom, r.Left + r.Width / 2, r.Bottom - r.Height / 5);
                g.DrawLine(p, r.Left + r.Width / 3, r.Bottom - r.Height / 5, r.Right - r.Width / 3, r.Bottom - r.Height / 5);
            }
        }

        private static void DrawGridIcon(Graphics g, Rectangle r, Color color)
        {
            using (var b = new SolidBrush(color))
            {
                int s = r.Width / 3;
                int gap = Math.Max(1, r.Width / 12);
                for (int i = 0; i < 2; i++)
                    for (int j = 0; j < 2; j++)
                        g.FillRectangle(b,
                            r.Left + r.Width / 8 + i * (s + gap),
                            r.Top + r.Height / 8 + j * (s + gap), s, s);
            }
        }

        private void PaintScrollbar(Graphics g)
        {
            int viewH = _rPage.Bottom - RowsTop;
            if (_contentHeight <= viewH) return;

            int trackY = RowsTop;
            int trackH = _rPage.Bottom - RowsTop - Px(2);
            int thumbH = Math.Max(Px(26), (int)(trackH * (float)viewH / _contentHeight));
            int maxScroll = _contentHeight - viewH;
            int thumbY = trackY + (int)((trackH - thumbH) * (_scroll / (float)maxScroll));

            Theme.FillRound(g, new RectangleF(_rPage.Right - Px(9), trackY, Px(5), trackH), Px(2),
                Color.FromArgb(44, 44, 44));
            Theme.FillRound(g, new RectangleF(_rPage.Right - Px(9), thumbY, Px(5), thumbH), Px(2),
                Color.FromArgb(112, 112, 112));
        }

        private void PaintPopup(Graphics g)
        {
            using (var b = new SolidBrush(PopupBg))
                g.FillRectangle(b, _popupRect);
            using (var p = new Pen(PopupBorder))
                g.DrawRectangle(p, _popupRect.Left, _popupRect.Top, _popupRect.Width - 1, _popupRect.Height - 1);

            int itemH = Px(21);
            for (int i = 0; i < _openDrop.Options.Length; i++)
            {
                var ir = new Rectangle(_popupRect.Left + 1, _popupRect.Top + Px(3) + i * itemH, _popupRect.Width - 2, itemH);
                if (i == _popupHover)
                    using (var b = new SolidBrush(PopupHoverBg))
                        g.FillRectangle(b, ir);

                if (IsOptionSelected(_openDrop, _openDrop.Options[i]))
                {
                    using (var p = new Pen(PopupCheck, Math.Max(1.4f, Px(1))))
                    {
                        p.StartCap = LineCap.Round;
                        p.EndCap = LineCap.Round;
                        g.DrawLine(p, ir.Left + Px(8), ir.Top + itemH * 0.52f,
                                      ir.Left + Px(11), ir.Top + itemH * 0.7f);
                        g.DrawLine(p, ir.Left + Px(11), ir.Top + itemH * 0.7f,
                                      ir.Left + Px(17), ir.Top + itemH * 0.3f);
                    }
                }

                TextRenderer.DrawText(g, _openDrop.Options[i], _font,
                    new Rectangle(ir.Left + Px(24), ir.Top, ir.Width - Px(30), itemH),
                    PopupText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }
        }

        private bool IsOptionSelected(Row r, string option)
        {
            if (r.Multi)
            {
                HashSet<string> set;
                return _multis.TryGetValue(r.Key, out set) && set.Contains(option);
            }
            if (option == r.Value) return true;
            if (!string.IsNullOrEmpty(r.Value))
            {
                foreach (string part in r.Value.Split(','))
                    if (part.Trim() == option) return true;
            }
            return false;
        }

        private bool GetCheck(Row r)
        {
            bool v;
            return _checks.TryGetValue(r.Key, out v) && v;
        }

        private static void DrawInfoIcon(Graphics g, Rectangle r)
        {
            using (var b = new SolidBrush(Color.FromArgb(96, 160, 220)))
                g.FillEllipse(b, r);
            using (var f = new Font("Segoe UI", 7.5f, FontStyle.Bold))
            using (var b = new SolidBrush(Color.White))
            {
                var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString("i", f, b, new RectangleF(r.X, r.Y, r.Width, r.Height), fmt);
            }
        }

        /// <summary>灰色描边的小信息图标（Services 页标签后的 ⓘ）。</summary>
        private static void DrawInfoOutline(Graphics g, Rectangle r)
        {
            using (var p = new Pen(Color.FromArgb(150, 150, 150), Math.Max(1f, r.Width / 11f)))
                g.DrawEllipse(p, r.Left, r.Top, r.Width - 1, r.Height - 1);
            using (var f = new Font("Segoe UI", 6.5f, FontStyle.Bold))
            using (var b = new SolidBrush(Color.FromArgb(178, 178, 178)))
            {
                var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString("i", f, b, new RectangleF(r.X, r.Y - 0.5f, r.Width, r.Height), fmt);
            }
        }

        /// <summary>Tags/Layers 分区右侧的 + / − 小按钮。</summary>
        private static void DrawTagPlus(Graphics g, Rectangle r, bool plus)
        {
            int cx = r.Left + r.Width / 2;
            int cy = r.Top + r.Height / 2;
            int arm = r.Width / 3;
            using (var p = new Pen(Color.FromArgb(206, 206, 206), Math.Max(1f, r.Width / 12f)))
            {
                g.DrawLine(p, cx - arm, cy, cx + arm, cy);
                if (plus) g.DrawLine(p, cx, cy - arm, cx, cy + arm);
            }
        }

        /// <summary>页头右上角的 帮助 / 设置 / 菜单 三个图标。</summary>
        private void DrawHeaderIcons(Graphics g, Rectangle head)
        {
            Color ic = Color.FromArgb(176, 176, 176);
            int cy = head.Top + head.Height / 2;

            // ?
            int hx = head.Right - Px(70);
            using (var p = new Pen(ic, Math.Max(1f, Px(1))))
                g.DrawEllipse(p, hx, cy - Px(6), Px(12), Px(12));
            using (var f = new Font("Segoe UI", 6.5f, FontStyle.Bold))
            using (var b = new SolidBrush(ic))
            {
                var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString("?", f, b, new RectangleF(hx, cy - Px(7), Px(12), Px(12)), fmt);
            }

            // 滑杆设置
            int sx = head.Right - Px(44);
            using (var p = new Pen(ic, Math.Max(1f, Px(1))))
            {
                g.DrawLine(p, sx, cy - Px(5), sx + Px(13), cy - Px(5));
                g.DrawLine(p, sx, cy + Px(1), sx + Px(13), cy + Px(1));
                g.DrawLine(p, sx, cy + Px(6), sx + Px(13), cy + Px(6));
            }
            using (var b = new SolidBrush(ic))
            {
                g.FillRectangle(b, sx + Px(2), cy - Px(7), Px(3), Px(4));
                g.FillRectangle(b, sx + Px(8), cy - Px(1), Px(3), Px(4));
                g.FillRectangle(b, sx + Px(4), cy + Px(4), Px(3), Px(4));
            }

            // 更多
            int mx = head.Right - Px(18);
            using (var b = new SolidBrush(ic))
            {
                g.FillEllipse(b, mx, cy - Px(6), Px(2), Px(2));
                g.FillEllipse(b, mx, cy - Px(1), Px(2), Px(2));
                g.FillEllipse(b, mx, cy + Px(4), Px(2), Px(2));
            }
        }

        // ==================== 交互 ====================

        private string HitTest(Point p)
        {
            if (_openDrop != null && _popupRect.Contains(p)) return "popup";
            if (_rClose.Contains(p)) return "close";
            for (int i = 0; i < _catRects.Length; i++)
                if (_catRects[i].Contains(p)) return "cat:" + i;

            if (IsMemory)
            {
                for (int i = 0; i < _memTabRects.Length; i++)
                    if (_memTabRects[i].Contains(p)) return "memtab:" + i;
            }

            if (IsPhysics2D)
            {
                for (int i = 0; i < _p2dTabRects.Length; i++)
                    if (_p2dTabRects[i].Contains(p)) return "p2dtab:" + i;
            }

            if (CurrentCategory == "Player")
            {
                for (int i = 0; i < _platRects.Length; i++)
                    if (_platRects[i].Contains(p)) return "plat:" + i;
            }

            if (p.Y > RowsTop - Px(2) && p.Y < _rPage.Bottom)
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    Row r = _rows[i];
                    if (r.Link != null && r.LinkRect.Contains(p)) return "link:" + i;
                    if (r.Kind == "sbtn" && r.Field.Contains(p)) return "act:" + i;
                    if (r.Kind == "labelbtn" && r.Field.Contains(p)) return "act:" + i;
                    if (r.Kind == "linkline" && r.LinkRect.Contains(p)) return "act:" + i;
                    if (r.Kind == "importbtn" && r.Field.Contains(p)) return "act:" + i;
                    if (r.Kind == "tagsect" && (r.Field.Contains(p) || r.LinkRect.Contains(p))) return "act:" + i;
                    if (r.Control == null) continue;
                    if (!r.Field.Contains(p)) continue;
                    if (r.Rect.Top < RowsTop - Px(2) || r.Rect.Bottom > _rPage.Bottom) continue;
                    return "ctl:" + i;
                }
            }

            if (CurrentCategory == "Adaptive Performance")
            {
                if (_rReadMore.Contains(p)) return "readmore";
                if (_rInstall.Contains(p)) return "install";
            }
            if (_rTitle.Contains(p)) return "title";
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (_dragSlider)
            {
                for (int i = 0; i < _rows.Count; i++)
                    if (_rows[i].Control == "slider" && _rows[i].Field.Contains(new Point(_rows[i].Field.Left, e.Y)))
                    {
                        ApplySlider(_rows[i], e.X);
                        break;
                    }
            }

            if (_openDrop != null)
            {
                int pi = PopupIndexAt(e.Location);
                if (pi != _popupHover)
                {
                    _popupHover = pi;
                    Invalidate();
                }
                Cursor = pi >= 0 ? Cursors.Hand : Cursors.Default;
                return;
            }

            string hit = HitTest(e.Location);
            if (hit != _hot)
            {
                _hot = hit;
                bool hand = false;
                if (hit != null)
                {
                    if (hit.StartsWith("ctl:", StringComparison.Ordinal))
                    {
                        int idx;
                        if (int.TryParse(hit.Substring(4), out idx) && idx >= 0 && idx < _rows.Count)
                        {
                            string c = _rows[idx].Control;
                            hand = c == "dropdown" || c == "check" || c == "slider";
                        }
                    }
                    else hand = hit != "title" && !hit.StartsWith("row:", StringComparison.Ordinal);
                }
                Cursor = hand ? Cursors.Hand : Cursors.Default;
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

            // 下拉弹层优先
            if (_openDrop != null)
            {
                int pi = PopupIndexAt(e.Location);
                if (pi >= 0)
                {
                    ApplyOption(_openDrop, _openDrop.Options[pi]);
                    return;
                }
                _openDrop = null;
                Invalidate();
            }

            CommitEdit();

            string hit = HitTest(e.Location);
            if (hit == "title")
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
                return;
            }
            if (hit == "close") { Close(); return; }

            if (hit != null && hit.StartsWith("memtab:", StringComparison.Ordinal))
            {
                int idx = int.Parse(hit.Substring(7));
                if (idx != _memTab)
                {
                    _memTab = idx;
                    BuildPage();
                    Invalidate();
                }
                return;
            }

            if (hit != null && hit.StartsWith("p2dtab:", StringComparison.Ordinal))
            {
                int idx = int.Parse(hit.Substring(7));
                if (idx != _p2dTab)
                {
                    _p2dTab = idx;
                    BuildPage();
                    Invalidate();
                }
                return;
            }

            if (hit != null && hit.StartsWith("plat:", StringComparison.Ordinal))
            {
                int idx = int.Parse(hit.Substring(5));
                if (idx != _playerPlat)
                {
                    _playerPlat = idx;
                    BuildPage();
                    Invalidate();
                }
                return;
            }

            if (hit != null && hit.StartsWith("cat:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(hit.Substring(4), out idx))
                {
                    if (idx >= 0 && idx < Categories.Length && Categories[idx] == "Version Control"
                        && e.X < _catRects[idx].Left + Px(18))
                    {
                        _vcOpen = !_vcOpen;
                        RecalcLayout();
                        Invalidate();
                    }
                    else SetCategory(idx);
                }
                return;
            }

            if (hit != null && hit.StartsWith("act:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(hit.Substring(4), out idx) && idx >= 0 && idx < _rows.Count)
                {
                    Row ar = _rows[idx];
                    if (ar.Kind == "linkline")
                        MessageBox.Show(this, "详细说明请参考团结引擎文档：" + ar.Label,
                            "Learn more", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    else if (ar.Kind == "importbtn")
                        MessageBox.Show(this,
                            "当前为演示编辑器，未接入包管理器，无法导入 " + ar.Label.Replace("Import ", "") + "。",
                            ar.Label, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    else if (ar.Kind == "sbtn")
                        MessageBox.Show(this, "当前为演示编辑器，未接入云端服务。",
                            ar.Label, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    else if (ar.Kind == "labelbtn")
                        MessageBox.Show(this, "当前为演示编辑器，未接入 Unity 版本控制服务。",
                            ar.Value, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    Invalidate();
                }
                return;
            }

            if (hit != null && hit.StartsWith("ctl:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(hit.Substring(4), out idx) && idx >= 0 && idx < _rows.Count)
                {
                    Row r = _rows[idx];
                    switch (r.Control)
                    {
                        case "check":
                            _checks[r.Key] = !GetCheck(r);
                            break;
                        case "dropdown":
                            if (r.Options != null && r.Options.Length > 0) OpenPopup(r);
                            break;
                        case "text":
                            _editRow = r;
                            _editText = r.Value;
                            _editFresh = true;
                            break;
                        case "slider":
                            _dragSlider = true;
                            ApplySlider(r, e.X);
                            break;
                    }
                    Invalidate();
                }
                return;
            }

            if (hit != null && hit.StartsWith("link:", StringComparison.Ordinal))
            {
                MessageBox.Show(this,
                    "详细说明请参考团结引擎文档 Project Settings 页面。",
                    "Learn more", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (hit == "readmore")
            {
                MessageBox.Show(this, "Adaptive Performance 文档：https://docs.unity3d.com/Packages/com.unity.adaptiveperformance",
                    "Read more", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (hit == "install")
            {
                MessageBox.Show(this, "当前为演示引擎，未接入 Package Manager。\n安装 Adaptive Performance 的功能暂不可用。",
                    "Install Adaptive Performance", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
                _dragSlider = false;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e.X < _rSide.Right) return;
            int viewH = _rPage.Bottom - RowsTop;
            int maxScroll = Math.Max(0, _contentHeight - viewH);
            if (maxScroll <= 0) return;
            _scroll -= (e.Delta / 120) * Px(48);
            _scroll = Math.Max(0, Math.Min(maxScroll, _scroll));
            Invalidate();
        }

        private void OpenPopup(Row r)
        {
            _openDrop = r;
            _popupHover = -1;

            int itemH = Px(21);
            int width = Px(110);
            foreach (string o in r.Options)
            {
                int tw = TextRenderer.MeasureText(o, _font, new Size(10000, 100), TextFormatFlags.NoPadding).Width;
                width = Math.Max(width, tw + Px(48));
            }
            width = Math.Min(width, _rPage.Width - Px(20));
            int height = r.Options.Length * itemH + Px(6);
            int x = r.Field.Left;
            int y = r.Field.Bottom + Px(1);
            if (y + height > _rPage.Bottom - Px(4))
                y = Math.Max(_rPage.Top + Px(36), r.Field.Top - height - Px(1));
            _popupRect = new Rectangle(x, y, width, height);
        }

        private int PopupIndexAt(Point p)
        {
            if (_openDrop == null || !_popupRect.Contains(p)) return -1;
            int itemH = Px(21);
            int idx = (p.Y - _popupRect.Top - Px(3)) / itemH;
            if (idx < 0 || idx >= _openDrop.Options.Length) return -1;
            return idx;
        }

        private void ApplyOption(Row r, string option)
        {
            if (r.Multi)
            {
                HashSet<string> set;
                if (!_multis.TryGetValue(r.Key, out set))
                {
                    set = new HashSet<string>();
                    _multis[r.Key] = set;
                }

                if (option == "Nothing")
                {
                    set.Clear();
                }
                else
                {
                    if (set.Contains(option)) set.Remove(option);
                    else set.Add(option);
                    set.Remove("Nothing");
                }
                r.Value = BuildMultiValue(r);
                _texts[r.Key] = r.Value;
                Invalidate();
            }
            else
            {
                r.Value = option;
                _texts[r.Key] = option;
                if (r.Trail != null)
                {
                    string num = option;
                    int sp = num.IndexOf(" fps", StringComparison.Ordinal);
                    if (sp > 0) num = num.Substring(0, sp);
                    int colon = num.LastIndexOf(':');
                    if (colon >= 0) num = num.Substring(colon + 1);
                    r.Trail = num.Trim();
                }
                _openDrop = null;
                Invalidate();
            }
        }

        private void ApplySlider(Row r, int mouseX)
        {
            int left = r.Field.Left + Px(8);
            int right = r.Field.Right - Px(54);
            if (right <= left) return;
            float frac = (mouseX - left) / (float)(right - left);
            frac = Math.Max(0f, Math.Min(1f, frac));
            float v = (float)Math.Round(frac * (r.Max > 0f ? r.Max : 100f));
            _sliders[r.Key] = v;
            r.Value = ((int)v).ToString();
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
                    return;
                }
                if (e.KeyCode == Keys.Enter)
                {
                    CommitEdit();
                    e.Handled = true;
                    return;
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
                if (char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == ';' || c == '_' || c == ',' || c == ' ')
                    _editText += c;
                Invalidate();
            }
            e.Handled = true;
        }
    }
}
