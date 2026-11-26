using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Microsoft.CSharp;
using UnityEngine;
using DColor = System.Drawing.Color;
using UColor = UnityEngine.Color;

namespace WindowsFormsApp1
{
    /// <summary>Play 运行器统一接口：Tick / 输入 / 渲染 / 单步</summary>
    internal interface IPlayRunner : IDisposable
    {
        string Title { get; }
        string SourceNode { get; }
        void Tick(float deltaTime, int width, int height);
        bool HandleKeyDown(Keys key);
        bool HandleKeyUp(Keys key);
        void HandleMouseMove(int x, int y);
        void HandleMouseDown(MouseButtons button);
        void HandleMouseUp(MouseButtons button);
        void SetPaused(bool paused);
        void Render(Graphics g, Rectangle view);
        void StepOnce();
    }

    /// <summary>
    /// 真正的脚本运行器：Play 时把场景里挂载的 .cs 脚本动态编译成程序集，
    /// 实例化其中的 MonoBehaviour 并驱动 Awake / Start / Update，用 GDI+ 渲染结果。
    /// 不再为任何具体游戏写内置实现，玩家写什么脚本就运行什么。
    /// </summary>
    internal sealed class ScriptPlayRunner : IPlayRunner
    {
        private sealed class ScriptEntry
        {
            public string NodeName;
            public string TypeName;
            public string RelPath;
            public string AbsPath;
            public string DisplayFile;
            public Form1.ScriptComponentModel Component;
        }

        private static readonly System.Drawing.Font ErrorFont =
            new System.Drawing.Font("Microsoft YaHei", 9.5f, FontStyle.Regular, GraphicsUnit.Pixel);

        static ScriptPlayRunner()
        {
            // 动态编译出的脚本程序集引用的是本程序（Unity API 兼容层），
            // 某些宿主环境（例如反射加载本 exe）下按名称解析会失败，这里补一个解析回退。
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
            {
                Assembly self = typeof(MonoBehaviour).Assembly;
                try
                {
                    if (string.Equals(new AssemblyName(e.Name).Name, self.GetName().Name, StringComparison.OrdinalIgnoreCase))
                        return self;
                }
                catch { }
                return null;
            };
        }

        private readonly Action<string> _log;
        private readonly List<ScriptEntry> _entries = new List<ScriptEntry>();
        private readonly Dictionary<string, string> _tempToOriginal = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private Assembly _assembly;
        private string _tempDir;
        private string _error;
        private string _summary;
        private int _lastWidth = 800;
        private int _lastHeight = 600;

        public string Title { get { return "C# 脚本"; } }
        public string SourceNode { get; private set; }

        public bool HasError { get { return _error != null; } }
        public string Message { get { return _error ?? _summary ?? ""; } }

        public ScriptPlayRunner(Form1.SceneDocument scene, string projectRoot, Action<string> log, out string message)
        {
            _log = log;
            SourceNode = "";
            message = null;
            try
            {
                message = Build(scene, projectRoot);
            }
            catch (Exception ex)
            {
                _error = "Play 脚本运行失败：" + Unwrap(ex).Message;
            }
            if (_error != null) message = _error;
            else message = _summary;
        }

        // ==================== 编译与挂载 ====================

        private string Build(Form1.SceneDocument scene, string projectRoot)
        {
            CollectEntries(scene, projectRoot);
            if (_entries.Count == 0)
            {
                // 场景里没有挂脚本也能进入 Play：纯观察模式，只实例化并渲染场景内容，
                // 不编译脚本、不调用任何脚本生命周期（不会报“找不到脚本”）。
                UnityEngine.RuntimeScene.Reset();
                UnityEngine.Debug.Logger = delegate(string line)
                {
                    if (_log != null) _log("Play " + line);
                };
                CreateSceneCamera(scene);
                SourceNode = "";
                _summary = "当前场景没有已挂载并启用的脚本，进入纯观察模式：物体按 Transform 与材质正常显示，不运行脚本。";
                return _summary;
            }

            // 同一个脚本文件只编译一次
            List<string> distinctFiles = new List<string>();
            foreach (ScriptEntry e in _entries)
                if (!distinctFiles.Contains(e.AbsPath)) distinctFiles.Add(e.AbsPath);

            _tempDir = Path.Combine(Path.GetTempPath(), "TuanjiePlay_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            List<string> compileFiles = new List<string>();
            for (int i = 0; i < distinctFiles.Count; i++)
            {
                string source = ReadAllTextSmart(distinctFiles[i]);
                string original = Path.GetFileName(distinctFiles[i]);
                string tempPath = Path.Combine(_tempDir, i + "_" + original);
                File.WriteAllText(tempPath, source, new UTF8Encoding(true));
                compileFiles.Add(tempPath);
                _tempToOriginal[tempPath] = original;
            }

            string compileError;
            _assembly = Compile(compileFiles, out compileError);
            if (_assembly == null)
            {
                _error = compileError;
                return _error;
            }

            string typeLoadError;
            Type[] loadedTypes = SafeGetTypes(_assembly, out typeLoadError);
            if (loadedTypes.Length == 0)
            {
                _error = "脚本程序集已编译，但类型加载失败：" + typeLoadError;
                return _error;
            }

            UnityEngine.RuntimeScene.Reset();
            UnityEngine.Debug.Logger = delegate(string line)
            {
                if (_log != null) _log("Play " + line);
            };

            CreateSceneCamera(scene);

            int created = 0;
            List<string> missing = new List<string>();
            foreach (ScriptEntry entry in _entries)
            {
                Type type = FindBehaviourType(loadedTypes, entry.TypeName, entry.DisplayFile);
                if (type == null)
                {
                    missing.Add(entry.TypeName);
                    continue;
                }

                string goName = string.IsNullOrEmpty(entry.NodeName) ? type.Name : entry.NodeName;
                GameObject go = new GameObject(goName);
                MonoBehaviour behaviour = (MonoBehaviour)Activator.CreateInstance(type);
                go.AttachExisting(behaviour);
                ApplyParameters(behaviour, type, entry.Component);
                UnityEngine.RuntimeScene.InvokeAwake(behaviour);
                created++;
            }

            // 场景加载完成后的静态初始化（例如俄罗斯方块的自动挂载）
            UnityEngine.RuntimeScene.RunRuntimeInitialize(_assembly);

            if (created == 0)
            {
                _error = "脚本已编译，但没有找到可运行的 MonoBehaviour 类型："
                    + string.Join("、", missing.ToArray());
                return _error;
            }

            List<string> names = new List<string>();
            foreach (ScriptEntry e in _entries) names.Add(e.TypeName);
            SourceNode = string.Join(", ", names.ToArray());
            _summary = "已编译并运行真实脚本：" + string.Join("、", names.ToArray())
                + "（" + distinctFiles.Count + " 个文件）。Game 视图就是脚本的实际输出。";
            if (missing.Count > 0)
                _summary += "  未找到类型：" + string.Join("、", missing.ToArray());
            return _summary;
        }

        private void CollectEntries(Form1.SceneDocument scene, string projectRoot)
        {
            _entries.Clear();
            if (scene == null || scene.nodes == null) return;

            foreach (Form1.SceneNodeModel node in scene.nodes)
            {
                if (node == null || !node.active || node.components == null) continue;
                foreach (Form1.ScriptComponentModel comp in node.components)
                {
                    if (comp == null || !comp.enabled) continue;
                    if (string.IsNullOrEmpty(comp.type) && string.IsNullOrEmpty(comp.path)) continue;

                    string abs = ResolveScriptPath(projectRoot, comp);
                    if (abs == null) continue;

                    _entries.Add(new ScriptEntry
                    {
                        NodeName = node.name,
                        TypeName = comp.type,
                        RelPath = comp.path,
                        AbsPath = abs,
                        DisplayFile = Path.GetFileName(abs),
                        Component = comp
                    });
                }
            }
        }

        /// <summary>把场景里记录的相对路径解析成磁盘文件；找不到时按类型名在工程里搜一遍</summary>
        private static string ResolveScriptPath(string projectRoot, Form1.ScriptComponentModel comp)
        {
            if (!string.IsNullOrEmpty(projectRoot))
            {
                if (!string.IsNullOrEmpty(comp.path))
                {
                    try
                    {
                        string abs = Path.GetFullPath(Path.Combine(projectRoot, comp.path.Replace('/', Path.DirectorySeparatorChar)));
                        if (File.Exists(abs)) return abs;
                    }
                    catch { }
                }

                if (!string.IsNullOrEmpty(comp.type))
                {
                    string assets = Path.Combine(projectRoot, "Assets");
                    if (Directory.Exists(assets))
                    {
                        try
                        {
                            foreach (string file in Directory.GetFiles(assets, "*.cs", SearchOption.AllDirectories))
                            {
                                string stem = Path.GetFileNameWithoutExtension(file);
                                if (string.Equals(stem, comp.type, StringComparison.OrdinalIgnoreCase)) return file;
                                if (string.Equals(stem, Path.GetFileNameWithoutExtension(comp.path ?? ""), StringComparison.OrdinalIgnoreCase)) return file;
                            }
                        }
                        catch { }
                    }
                }
            }
            return null;
        }

        private static string ReadAllTextSmart(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            int offset = 0;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) offset = 3;
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset);
            }
            catch (DecoderFallbackException)
            {
                // 旧脚本常见 GBK 编码：严格 UTF-8 解码失败时回退到系统默认编码
                return Encoding.Default.GetString(bytes);
            }
        }

        private Assembly Compile(List<string> files, out string error)
        {
            error = null;
            using (CSharpCodeProvider provider = new CSharpCodeProvider())
            {
                CompilerParameters options = new CompilerParameters();
                options.GenerateInMemory = true;
                options.GenerateExecutable = false;
                options.TreatWarningsAsErrors = false;
                options.CompilerOptions = "/optimize+";
                options.ReferencedAssemblies.Add("System.dll");
                options.ReferencedAssemblies.Add("System.Core.dll");
                options.ReferencedAssemblies.Add("System.Drawing.dll");
                options.ReferencedAssemblies.Add("System.Windows.Forms.dll");
                options.ReferencedAssemblies.Add(typeof(MonoBehaviour).Assembly.Location);

                CompilerResults results = provider.CompileAssemblyFromFile(options, files.ToArray());
                if (results.Errors.HasErrors)
                {
                    StringBuilder sb = new StringBuilder("脚本编译失败：");
                    int shown = 0;
                    foreach (CompilerError err in results.Errors)
                    {
                        if (err.IsWarning) continue;
                        sb.Append("\n");
                        sb.Append(DisplayFileName(err.FileName));
                        sb.Append("(").Append(err.Line).Append(",").Append(err.Column).Append(")：").Append(err.ErrorText);
                        shown++;
                        if (shown >= 8)
                        {
                            sb.Append("\n……");
                            break;
                        }
                    }
                    error = sb.ToString();
                    return null;
                }
                return results.CompiledAssembly;
            }
        }

        private string DisplayFileName(string tempPath)
        {
            if (string.IsNullOrEmpty(tempPath)) return "脚本";
            string original;
            if (_tempToOriginal.TryGetValue(tempPath, out original)) return original;
            string name = Path.GetFileName(tempPath);
            foreach (KeyValuePair<string, string> kv in _tempToOriginal)
                if (string.Equals(Path.GetFileName(kv.Key), name, StringComparison.OrdinalIgnoreCase)) return kv.Value;
            int idx = name.IndexOf('_');
            return idx >= 0 && idx + 1 < name.Length ? name.Substring(idx + 1) : name;
        }

        private static Type FindBehaviourType(Type[] types, string typeName, string fileName)
        {
            Type fallback = null;
            string stem = string.IsNullOrEmpty(fileName) ? null : Path.GetFileNameWithoutExtension(fileName);
            foreach (Type type in types)
            {
                if (type == null || !typeof(MonoBehaviour).IsAssignableFrom(type) || type.IsAbstract) continue;
                if (fallback == null) fallback = type;
                if (!string.IsNullOrEmpty(typeName) && string.Equals(type.Name, typeName, StringComparison.OrdinalIgnoreCase))
                    return type;
                if (!string.IsNullOrEmpty(stem) && string.Equals(type.Name, stem, StringComparison.OrdinalIgnoreCase))
                    return type;
            }
            return fallback;
        }

        private static Type[] SafeGetTypes(Assembly assembly, out string loadError)
        {
            loadError = null;
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                List<string> messages = new List<string>();
                if (ex.LoaderExceptions != null)
                {
                    foreach (Exception inner in ex.LoaderExceptions)
                    {
                        if (inner == null) continue;
                        string text = Unwrap(inner).Message;
                        if (!messages.Contains(text)) messages.Add(text);
                    }
                }
                loadError = messages.Count > 0 ? string.Join("\n", messages.ToArray()) : ex.Message;
                List<Type> partial = new List<Type>();
                if (ex.Types != null)
                {
                    foreach (Type t in ex.Types)
                    {
                        if (t == null) continue;
                        try
                        {
                            if (typeof(MonoBehaviour).IsAssignableFrom(t)) partial.Add(t);
                        }
                        catch { }
                    }
                }
                return partial.ToArray();
            }
        }

        /// <summary>把场景里的主相机参数带进运行时，脚本里 Camera.main 才能拿到场景相机</summary>
        private static void CreateSceneCamera(Form1.SceneDocument scene)
        {
            if (scene == null || scene.nodes == null) return;

            // 优先带 MainCamera 标签的激活相机节点，其次取第一个激活相机节点（与运行时 Camera.main 优先级一致）
            Form1.SceneNodeModel picked = null;
            foreach (Form1.SceneNodeModel node in scene.nodes)
            {
                if (node == null || !node.active) continue;
                if (!string.Equals(node.type, "Camera", StringComparison.OrdinalIgnoreCase)) continue;
                if (node.transform == null || node.transform.position == null) continue;
                if (string.Equals(node.tag, "MainCamera", StringComparison.OrdinalIgnoreCase))
                {
                    picked = node;
                    break;
                }
                if (picked == null) picked = node;
            }
            if (picked == null) return;

            {
                // 相机节点存在就带进来（位置 / 朝向 / 投影 / 背景），脚本可继续修改它
                GameObject go = new GameObject(string.IsNullOrEmpty(picked.name) ? "Main Camera" : picked.name);
                go.tag = "MainCamera";
                go.transform.position = new Vector3(picked.transform.position.x, picked.transform.position.y, picked.transform.position.z);
                Form1.Vec3Model rot = picked.transform.rotation;
                go.transform.rotation = Quaternion.Euler(
                    rot == null ? 0f : rot.x, rot == null ? 0f : rot.y, rot == null ? 0f : rot.z);
                Camera cam = go.AddComponent<Camera>();
                // 标记为“场景自带相机”：运行时若存在脚本创建的玩家相机（Player 层级或 MainCamera tag），优先用后者
                cam.isSceneCamera = true;
                Form1.CameraModel model = picked.camera;
                if (model != null)
                {
                    cam.orthographic = !string.Equals(model.projection, "Perspective", StringComparison.OrdinalIgnoreCase);
                    if (model.size > 0f) cam.orthographicSize = model.size;
                    if (model.fieldOfView > 0f) cam.fieldOfView = model.fieldOfView;
                    cam.clearFlags = ParseClearFlags(model.clearFlags);
                    if (!string.IsNullOrEmpty(model.background)) cam.backgroundColor = ParseColor(model.background, cam.backgroundColor);
                }
            }
        }

        private static UnityEngine.CameraClearFlags ParseClearFlags(string text)
        {
            if (string.Equals(text, "Solid Color", StringComparison.OrdinalIgnoreCase)) return UnityEngine.CameraClearFlags.SolidColor;
            if (string.Equals(text, "Depth Only", StringComparison.OrdinalIgnoreCase)) return UnityEngine.CameraClearFlags.Depth;
            if (string.Equals(text, "Don't Clear", StringComparison.OrdinalIgnoreCase)) return UnityEngine.CameraClearFlags.Nothing;
            return UnityEngine.CameraClearFlags.Skybox;
        }

        private static void ApplyParameters(MonoBehaviour behaviour, Type type, Form1.ScriptComponentModel comp)
        {
            if (comp == null || comp.parameters == null || comp.parameters.Count == 0) return;
            foreach (KeyValuePair<string, object> kv in comp.parameters)
            {
                if (string.IsNullOrEmpty(kv.Key) || kv.Value == null) continue;
                try
                {
                    FieldInfo field = type.GetField(kv.Key, BindingFlags.Instance | BindingFlags.Public);
                    if (field == null || field.IsInitOnly || field.IsLiteral) continue;
                    string text = Convert.ToString(kv.Value, System.Globalization.CultureInfo.InvariantCulture);

                    if (field.FieldType == typeof(int)) field.SetValue(behaviour, Convert.ToInt32(kv.Value, System.Globalization.CultureInfo.InvariantCulture));
                    else if (field.FieldType == typeof(float)) field.SetValue(behaviour, Convert.ToSingle(kv.Value, System.Globalization.CultureInfo.InvariantCulture));
                    else if (field.FieldType == typeof(bool)) field.SetValue(behaviour, Convert.ToBoolean(kv.Value, System.Globalization.CultureInfo.InvariantCulture));
                    else if (field.FieldType == typeof(string)) field.SetValue(behaviour, text);
                    else if (field.FieldType == typeof(UColor)) field.SetValue(behaviour, ParseColor(text, (UColor)field.GetValue(behaviour)));
                }
                catch { }
            }
        }

        private static UColor ParseColor(string hex, UColor fallback)
        {
            if (string.IsNullOrEmpty(hex)) return fallback;
            string s = hex.Trim().TrimStart('#');
            if (s.Length != 6 && s.Length != 8) return fallback;
            try
            {
                int r = Convert.ToInt32(s.Substring(0, 2), 16);
                int g = Convert.ToInt32(s.Substring(2, 2), 16);
                int b = Convert.ToInt32(s.Substring(4, 2), 16);
                float a = s.Length == 8 ? Convert.ToInt32(s.Substring(6, 2), 16) / 255f : 1f;
                return new UColor(r / 255f, g / 255f, b / 255f, a);
            }
            catch { return fallback; }
        }

        // ==================== 运行 ====================

        public void Tick(float deltaTime, int width, int height)
        {
            if (width > 1) _lastWidth = width;
            if (height > 1) _lastHeight = height;
            if (_error != null) return;

            UnityEngine.Screen.width = _lastWidth;
            UnityEngine.Screen.height = _lastHeight;
            try
            {
                UnityEngine.RuntimeScene.Tick(deltaTime);
            }
            catch (Exception ex)
            {
                _error = "脚本运行时报错：" + Unwrap(ex).Message;
                if (_log != null) _log("Play: " + _error);
            }
            finally
            {
                UnityEngine.Input.EndFrame();
            }
        }

        public void StepOnce()
        {
            Tick(1f / 60f, _lastWidth, _lastHeight);
        }

        public void SetPaused(bool paused)
        {
            // 暂停由编辑器冻结 Tick 实现，这里无需额外处理
        }

        public bool HandleKeyDown(Keys key)
        {
            if (_error != null) return true;
            KeyCode code = MapKey(key);
            if (code != KeyCode.None) UnityEngine.Input.Press(code);
            return true;
        }

        public bool HandleKeyUp(Keys key)
        {
            KeyCode code = MapKey(key);
            if (code != KeyCode.None) UnityEngine.Input.Release(code);
            return true;
        }

        /// <summary>Game 视口内的鼠标移动转发给脚本（坐标是视口客户区坐标）</summary>
        public void HandleMouseMove(int x, int y)
        {
            UnityEngine.Input.SetMousePosition(x, y);
        }

        public void HandleMouseDown(MouseButtons button)
        {
            UnityEngine.Input.PressMouse(ToMouseIndex(button));
        }

        public void HandleMouseUp(MouseButtons button)
        {
            UnityEngine.Input.ReleaseMouse(ToMouseIndex(button));
        }

        private static int ToMouseIndex(MouseButtons button)
        {
            if (button == MouseButtons.Right) return 1;
            if (button == MouseButtons.Middle) return 2;
            return 0;
        }

        private static KeyCode MapKey(Keys key)
        {
            switch (key)
            {
                case Keys.Up: return KeyCode.UpArrow;
                case Keys.Down: return KeyCode.DownArrow;
                case Keys.Left: return KeyCode.LeftArrow;
                case Keys.Right: return KeyCode.RightArrow;
                case Keys.Space: return KeyCode.Space;
                case Keys.Enter: return KeyCode.Return;
                case Keys.Escape: return KeyCode.Escape;
                case Keys.Back: return KeyCode.Backspace;
                case Keys.Tab: return KeyCode.Tab;
                case Keys.Delete: return KeyCode.Delete;
                case Keys.Home: return KeyCode.Home;
                case Keys.End: return KeyCode.End;
                case Keys.PageUp: return KeyCode.PageUp;
                case Keys.PageDown: return KeyCode.PageDown;
                case Keys.Insert: return KeyCode.Insert;
                case Keys.LControlKey: return KeyCode.LeftControl;
                case Keys.RControlKey: return KeyCode.RightControl;
                case Keys.LShiftKey: return KeyCode.LeftShift;
                case Keys.RShiftKey: return KeyCode.RightShift;
                case Keys.LMenu: return KeyCode.LeftAlt;
                case Keys.RMenu: return KeyCode.RightAlt;
            }
            if (key >= Keys.A && key <= Keys.Z)
                return (KeyCode)((int)KeyCode.A + (key - Keys.A));
            if (key >= Keys.D0 && key <= Keys.D9)
                return (KeyCode)((int)KeyCode.Alpha0 + (key - Keys.D0));
            if (key >= Keys.F1 && key <= Keys.F12)
                return (KeyCode)((int)KeyCode.F1 + (key - Keys.F1));

            KeyCode parsed;
            if (Enum.TryParse<KeyCode>(key.ToString(), out parsed)) return parsed;
            return KeyCode.None;
        }

        public void Render(Graphics g, Rectangle view)
        {
            if (_error != null)
            {
                using (SolidBrush brush = new SolidBrush(DColor.FromArgb(20, 22, 26)))
                    g.FillRectangle(brush, view);
                int pad = Math.Max(8, view.Width / 30);
                Rectangle textRect = Rectangle.Inflate(view, -pad, -pad);
                TextRenderer.DrawText(g, _error, ErrorFont, textRect, DColor.Gainsboro,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                return;
            }

            try
            {
                UnityEngine.RuntimeRender.Render(g, view);
            }
            catch (Exception ex)
            {
                _error = "脚本渲染报错：" + Unwrap(ex).Message;
                if (_log != null) _log("Play: " + _error);
            }
        }

        private static Exception Unwrap(Exception ex)
        {
            while (ex is TargetInvocationException && ex.InnerException != null) ex = ex.InnerException;
            return ex;
        }

        public void Dispose()
        {
            UnityEngine.RuntimeScene.Reset();
            if (!string.IsNullOrEmpty(_tempDir))
            {
                try { Directory.Delete(_tempDir, true); }
                catch { }
                _tempDir = null;
            }
        }
    }
}
