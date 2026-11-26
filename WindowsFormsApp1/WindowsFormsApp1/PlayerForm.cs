using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    /// <summary>
    /// 打包后的独立游戏窗口：读取 Game_Data（game.json / scene.json / Assets），
    /// 用 ScriptPlayRunner 动态编译并运行场景里挂载的脚本，窗口本身不包含编辑器 UI。
    /// </summary>
    internal sealed class PlayerForm : Form
    {
        private readonly string _dataRoot;
        private readonly string _productName;
        private readonly string _logPath;
        private readonly Timer _timer = new Timer { Interval = 16 };
        private readonly Stopwatch _watch = Stopwatch.StartNew();

        private IPlayRunner _runner;
        private double _lastTime;
        private string _startupError;

        public PlayerForm(string baseDir)
        {
            _dataRoot = Path.Combine(baseDir, "Game_Data");
            _logPath = Path.Combine(_dataRoot, "player.log");

            string manifestPath = Path.Combine(_dataRoot, "game.json");
            var serializer = new JavaScriptSerializer();
            Dictionary<string, object> manifest =
                serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(manifestPath));
            if (manifest == null) manifest = new Dictionary<string, object>();

            _productName = ReadString(manifest, "productName", "My Game");
            int width = ReadInt(manifest, "width", 960);
            int height = ReadInt(manifest, "height", 540);
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            width = Math.Max(320, Math.Min(width, work.Width - 80));
            height = Math.Max(240, Math.Min(height, work.Height - 80));

            Text = _productName;
            ClientSize = new Size(width, height);
            MinimumSize = new Size(320, 240);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.Black;
            DoubleBuffered = true;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            _timer.Tick += delegate { TickGame(); };
            Load += delegate { StartGame(); };
            FormClosed += delegate
            {
                _timer.Stop();
                if (_runner != null)
                {
                    try { _runner.Dispose(); }
                    catch { }
                    _runner = null;
                }
            };
        }

        private void StartGame()
        {
            try
            {
                string scenePath = Path.Combine(_dataRoot, "scene.json");
                if (!File.Exists(scenePath))
                    throw new FileNotFoundException("缺少 scene.json：" + scenePath);
                Form1.SceneDocument doc = Form1.SceneFromJson(File.ReadAllText(scenePath));
                if (doc == null) throw new InvalidOperationException("scene.json 解析失败。");

                string message;
                _runner = new ScriptPlayRunner(doc, _dataRoot, LogLine, out message);
                LogLine("Player: " + message);
            }
            catch (Exception ex)
            {
                _startupError = "游戏启动失败：\n" + ex.Message;
                LogLine("Player: 启动失败 " + ex.Message);
            }
            _lastTime = 0;
            _watch.Restart();
            _timer.Start();
        }

        private void TickGame()
        {
            double now = _watch.Elapsed.TotalSeconds;
            float dt = (float)(now - _lastTime);
            _lastTime = now;
            if (dt < 0f) dt = 0f;
            if (dt > 0.1f) dt = 0.1f;

            if (_runner != null)
            {
                try { _runner.Tick(dt, ClientSize.Width, ClientSize.Height); }
                catch (Exception ex)
                {
                    _startupError = "游戏运行出错：\n" + ex.Message;
                    LogLine("Player: 运行出错 " + ex);
                    _runner.Dispose();
                    _runner = null;
                }
            }
            Invalidate();
            SyncCursorLock();
        }

        private bool _cursorHidden;

        /// <summary>脚本锁定光标时隐藏指针并压回窗口中心（打包后的独立游戏同样支持第一人称视角）</summary>
        private void SyncCursorLock()
        {
            bool locked = _runner != null && UnityEngine.Cursor.lockState == UnityEngine.CursorLockMode.Locked;
            if (locked)
            {
                if (!_cursorHidden) { System.Windows.Forms.Cursor.Hide(); _cursorHidden = true; }
                Point center = PointToScreen(new Point(ClientSize.Width / 2, ClientSize.Height / 2));
                if (System.Windows.Forms.Cursor.Position != center)
                    System.Windows.Forms.Cursor.Position = center;
                // 回中后把鼠标基准点也挪到中心，保证下一帧位移是从中心算起的
                UnityEngine.Input.SetMousePositionSilent(ClientSize.Width / 2f, ClientSize.Height / 2f);
            }
            else if (_cursorHidden)
            {
                System.Windows.Forms.Cursor.Show();
                _cursorHidden = false;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_runner == null) return;
            if (UnityEngine.Cursor.lockState == UnityEngine.CursorLockMode.Locked
                && Math.Abs(e.X - ClientSize.Width / 2) <= 1
                && Math.Abs(e.Y - ClientSize.Height / 2) <= 1)
                return;
            _runner.HandleMouseMove(e.X, e.Y);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_runner == null) return;
            _runner.HandleMouseMove(e.X, e.Y);
            _runner.HandleMouseDown(e.Button);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_runner != null) _runner.HandleMouseUp(e.Button);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (_runner != null)
            {
                _runner.Render(g, ClientRectangle);
                return;
            }

            using (var b = new SolidBrush(Color.FromArgb(24, 24, 24)))
                g.FillRectangle(b, ClientRectangle);
            if (!string.IsNullOrEmpty(_startupError))
            {
                using (var font = new Font("Microsoft YaHei", 10f))
                using (var brush = new SolidBrush(Color.FromArgb(240, 120, 120)))
                    g.DrawString(_startupError, font, brush,
                        new RectangleF(20, 20, Math.Max(100, ClientSize.Width - 40), Math.Max(100, ClientSize.Height - 40)));
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_runner != null && _runner.HandleKeyDown(e.KeyCode))
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (_runner != null && _runner.HandleKeyUp(e.KeyCode))
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyUp(e);
        }

        private void LogLine(string text)
        {
            try
            {
                File.AppendAllText(_logPath,
                    DateTime.Now.ToString("HH:mm:ss") + "  " + text + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            catch { }
        }

        private static string ReadString(Dictionary<string, object> dict, string key, string fallback)
        {
            object value;
            if (dict.TryGetValue(key, out value) && value != null)
            {
                string s = value as string;
                if (s != null && s.Length > 0) return s;
            }
            return fallback;
        }

        private static int ReadInt(Dictionary<string, object> dict, string key, int fallback)
        {
            object value;
            if (dict.TryGetValue(key, out value) && value != null)
            {
                try { return Convert.ToInt32(value); }
                catch { }
            }
            return fallback;
        }
    }
}
