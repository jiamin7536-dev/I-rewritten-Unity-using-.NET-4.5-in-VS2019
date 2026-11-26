using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Text;

// ============================================================================
// 运行时 Unity API 兼容层（只做“真正运行玩家脚本”所需的最小实现）
// ----------------------------------------------------------------------------
// 玩家的 .cs 脚本按 UnityEngine / UnityEngine.UI 的写法编写，编辑器 Play 时把
// 这些脚本动态编译成程序集，由本文件里的类型提供运行环境与 GDI+ 渲染。
// ============================================================================

namespace UnityEngine
{
    // ==================== 基础数学类型 ====================

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public static Vector2 one { get { return new Vector2(1f, 1f); } }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public Vector2 normalized
        {
            get
            {
                float m = magnitude;
                return m > 1E-06f ? new Vector2(x / m, y / m) : zero;
            }
        }
        public static float Distance(Vector2 a, Vector2 b) { return (a - b).magnitude; }
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t)
        {
            t = Mathf.Clamp01(t);
            return new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);
        }
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
        public static Vector2 operator *(float b, Vector2 a) { return new Vector2(a.x * b, a.y * b); }
        public static Vector2 operator /(Vector2 a, float b) { return new Vector2(a.x / b, a.y / b); }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator -(Vector2 a) { return new Vector2(-a.x, -a.y); }
        public override string ToString() { return "(" + x + ", " + y + ")"; }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public Vector3(float x, float y) { this.x = x; this.y = y; this.z = 0f; }
        public static Vector3 zero { get { return new Vector3(0f, 0f, 0f); } }
        public static Vector3 one { get { return new Vector3(1f, 1f, 1f); } }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y + z * z); } }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public Vector3 normalized
        {
            get
            {
                float m = magnitude;
                return m > 1E-06f ? new Vector3(x / m, y / m, z / m) : zero;
            }
        }
        public static float Distance(Vector3 a, Vector3 b) { return (a - b).magnitude; }
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t)
        {
            t = Mathf.Clamp01(t);
            return new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
        }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static Vector3 operator -(Vector3 a) { return new Vector3(-a.x, -a.y, -a.z); }
        public static Vector3 operator *(Vector3 a, float b) { return new Vector3(a.x * b, a.y * b, a.z * b); }
        public static Vector3 operator *(float b, Vector3 a) { return new Vector3(a.x * b, a.y * b, a.z * b); }
        public static Vector3 operator /(Vector3 a, float b) { return new Vector3(a.x / b, a.y / b, a.z / b); }
        public override string ToString() { return "(" + x + ", " + y + ", " + z + ")"; }
    }

    public struct Vector2Int : IEquatable<Vector2Int>
    {
        public int x, y;
        public Vector2Int(int x, int y) { this.x = x; this.y = y; }
        public static Vector2Int zero { get { return new Vector2Int(0, 0); } }
        public static Vector2Int one { get { return new Vector2Int(1, 1); } }
        public static Vector2Int up { get { return new Vector2Int(0, 1); } }
        public static Vector2Int down { get { return new Vector2Int(0, -1); } }
        public static Vector2Int left { get { return new Vector2Int(-1, 0); } }
        public static Vector2Int right { get { return new Vector2Int(1, 0); } }
        public int sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2Int operator +(Vector2Int a, Vector2Int b) { return new Vector2Int(a.x + b.x, a.y + b.y); }
        public static Vector2Int operator -(Vector2Int a, Vector2Int b) { return new Vector2Int(a.x - b.x, a.y - b.y); }
        public static Vector2Int operator -(Vector2Int a) { return new Vector2Int(-a.x, -a.y); }
        public static Vector2Int operator *(Vector2Int a, int b) { return new Vector2Int(a.x * b, a.y * b); }
        public static Vector2Int operator *(int b, Vector2Int a) { return new Vector2Int(a.x * b, a.y * b); }
        public static bool operator ==(Vector2Int a, Vector2Int b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Vector2Int a, Vector2Int b) { return a.x != b.x || a.y != b.y; }
        public bool Equals(Vector2Int other) { return x == other.x && y == other.y; }
        public override bool Equals(object obj) { return obj is Vector2Int && Equals((Vector2Int)obj); }
        public override int GetHashCode() { return x * 73856093 ^ y * 19349663; }
        public override string ToString() { return "(" + x + ", " + y + ")"; }
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public Color(float r, float g, float b) { this.r = r; this.g = g; this.b = b; this.a = 1f; }
        public static Color white { get { return new Color(1f, 1f, 1f, 1f); } }
        public static Color black { get { return new Color(0f, 0f, 0f, 1f); } }
        public static Color clear { get { return new Color(0f, 0f, 0f, 0f); } }
        public static Color red { get { return new Color(1f, 0f, 0f, 1f); } }
        public static Color green { get { return new Color(0f, 1f, 0f, 1f); } }
        public static Color blue { get { return new Color(0f, 0f, 1f, 1f); } }
        public static Color yellow { get { return new Color(1f, 0.92f, 0.016f, 1f); } }
        public static Color cyan { get { return new Color(0f, 1f, 1f, 1f); } }
        public static Color magenta { get { return new Color(1f, 0f, 1f, 1f); } }
        public static Color gray { get { return new Color(0.5f, 0.5f, 0.5f, 1f); } }
        public static Color grey { get { return new Color(0.5f, 0.5f, 0.5f, 1f); } }
        public static Color operator *(Color a, float b) { return new Color(a.r * b, a.g * b, a.b * b, a.a * b); }
        public static Color operator +(Color a, Color b) { return new Color(a.r + b.r, a.g + b.g, a.b + b.b, a.a + b.a); }
        public static Color Lerp(Color a, Color b, float t)
        {
            t = Mathf.Clamp01(t);
            return new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);
        }
        public override string ToString() { return "RGBA(" + r + ", " + g + ", " + b + ", " + a + ")"; }
    }

    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static implicit operator Color32(Color c)
        {
            return new Color32(
                (byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(c.a) * 255f));
        }
        public static implicit operator Color(Color32 c)
        {
            return new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);
        }
    }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
    }

    public static class Mathf
    {
        public const float PI = 3.14159274f;
        public const float Deg2Rad = 0.0174532924f;
        public const float Rad2Deg = 57.29578f;
        public const float Epsilon = 1.401298E-45f;
        public const float Infinity = float.PositiveInfinity;

        public static float Max(float a, float b) { return a > b ? a : b; }
        public static int Max(int a, int b) { return a > b ? a : b; }
        public static float Min(float a, float b) { return a < b ? a : b; }
        public static int Min(int a, int b) { return a < b ? a : b; }
        public static float Abs(float a) { return a < 0f ? -a : a; }
        public static int Abs(int a) { return a < 0 ? -a : a; }
        public static float Sign(float a) { return a >= 0f ? 1f : -1f; }
        public static float Clamp01(float v) { return v < 0f ? 0f : (v > 1f ? 1f : v); }
        public static float Clamp(float v, float min, float max) { return v < min ? min : (v > max ? max : v); }
        public static int Clamp(int v, int min, int max) { return v < min ? min : (v > max ? max : v); }
        public static float Round(float v) { return (float)Math.Round(v, MidpointRounding.AwayFromZero); }
        public static int RoundToInt(float v) { return (int)Math.Round(v, MidpointRounding.AwayFromZero); }
        public static float Floor(float v) { return (float)Math.Floor(v); }
        public static int FloorToInt(float v) { return (int)Math.Floor(v); }
        public static float Ceil(float v) { return (float)Math.Ceiling(v); }
        public static int CeilToInt(float v) { return (int)Math.Ceiling(v); }
        public static float Sqrt(float v) { return (float)Math.Sqrt(v); }
        public static float Pow(float v, float p) { return (float)Math.Pow(v, p); }
        public static float Exp(float v) { return (float)Math.Exp(v); }
        public static float Log(float v) { return (float)Math.Log(v); }
        public static float Log(float v, float p) { return (float)Math.Log(v, p); }
        public static float Log10(float v) { return (float)Math.Log10(v); }
        public static float Sin(float v) { return (float)Math.Sin(v); }
        public static float Cos(float v) { return (float)Math.Cos(v); }
        public static float Tan(float v) { return (float)Math.Tan(v); }
        public static float Asin(float v) { return (float)Math.Asin(v); }
        public static float Acos(float v) { return (float)Math.Acos(v); }
        public static float Atan(float v) { return (float)Math.Atan(v); }
        public static float Atan2(float y, float x) { return (float)Math.Atan2(y, x); }
        public static bool Approximately(float a, float b) { return Math.Abs(b - a) < Math.Max(1E-06f * Math.Max(Math.Abs(a), Math.Abs(b)), 1.17549435E-38f * 8f); }
        public static float Lerp(float a, float b, float t) { return a + (b - a) * Clamp01(t); }
        public static float LerpUnclamped(float a, float b, float t) { return a + (b - a) * t; }
        public static float MoveTowards(float current, float target, float maxDelta)
        {
            if (Math.Abs(target - current) <= maxDelta) return target;
            return current + Sign(target - current) * maxDelta;
        }
        public static float SmoothStep(float from, float to, float t)
        {
            t = Clamp01(t);
            t = t * t * (3f - 2f * t);
            return to * t + from * (1f - t);
        }
        public static float Repeat(float t, float length)
        {
            if (length <= 0f) return 0f;
            return Clamp(t - (float)Math.Floor(t / length) * length, 0f, length);
        }
        public static float PingPong(float t, float length)
        {
            t = Repeat(t, length * 2f);
            return length - Math.Abs(t - length);
        }
    }

    public static class Random
    {
        private static readonly System.Random Rng = new System.Random();
        public static int Range(int min, int max) { return max <= min ? min : Rng.Next(min, max); }
        public static float Range(float min, float max) { return min + (float)Rng.NextDouble() * (max - min); }
        public static float value { get { return (float)Rng.NextDouble(); } }

        public static Vector2 insideUnitCircle
        {
            get
            {
                double angle = Rng.NextDouble() * Math.PI * 2.0;
                double radius = Math.Sqrt(Rng.NextDouble());
                return new Vector2((float)(Math.Cos(angle) * radius), (float)(Math.Sin(angle) * radius));
            }
        }
    }

    // ==================== 场景对象模型 ====================

    public class Object
    {
        public string name = "";
        public override string ToString() { return string.IsNullOrEmpty(name) ? GetType().Name : name; }

        public static T FindObjectOfType<T>() where T : class
        {
            foreach (GameObject go in RuntimeScene.GameObjects)
            {
                if (go == null || !go.activeInHierarchy) continue;
                foreach (Component c in go.components)
                {
                    T t = c as T;
                    if (t != null) return t;
                }
            }
            return null;
        }

        public static void Destroy(Object obj) { RuntimeScene.DestroyObject(obj); }
        public static void Destroy(Object obj, float delay) { RuntimeScene.DestroyObject(obj); }
        public static void DestroyImmediate(Object obj) { RuntimeScene.DestroyObject(obj); }
        public static void DontDestroyOnLoad(Object target) { }
    }

    public class Transform : Component
    {
        public Vector3 position = Vector3.zero;
        public Vector3 localScale = Vector3.one;
        public Quaternion rotation = Quaternion.identity;
        public Transform parent { get; set; }

        public Vector3 localPosition
        {
            get { return position; }
            set { position = value; }
        }

        public Quaternion localRotation
        {
            get { return rotation; }
            set { rotation = value; }
        }

        public Vector3 eulerAngles
        {
            get { return rotation.eulerAngles; }
            set { rotation = Quaternion.Euler(value); }
        }

        public Vector3 localEulerAngles
        {
            get { return rotation.eulerAngles; }
            set { rotation = Quaternion.Euler(value); }
        }

        public Vector3 forward { get { return rotation * new Vector3(0f, 0f, 1f); } }
        public Vector3 right { get { return rotation * new Vector3(1f, 0f, 0f); } }
        public Vector3 up { get { return rotation * new Vector3(0f, 1f, 0f); } }

        public void Rotate(float xAngle, float yAngle, float zAngle)
        {
            rotation = Quaternion.Euler(xAngle, yAngle, zAngle) * rotation;
        }

        public void Rotate(Vector3 axis, float angle)
        {
            rotation = Quaternion.AngleAxis(angle, axis) * rotation;
        }

        public void LookAt(Vector3 worldPosition)
        {
            Vector3 dir = (worldPosition - position).normalized;
            if (dir.sqrMagnitude < 1E-08f) return;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
            rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        public void LookAt(Transform target) { if (target != null) LookAt(target.position); }

        public Vector3 TransformPoint(Vector3 local)
        {
            return position + rotation * new Vector3(local.x * localScale.x, local.y * localScale.y, local.z * localScale.z);
        }

        public Vector3 TransformDirection(Vector3 local) { return rotation * local; }

        public Vector3 InverseTransformPoint(Vector3 world)
        {
            Vector3 d = world - position;
            Vector3 local = InverseRotate(d);
            return new Vector3(
                Math.Abs(localScale.x) > 1E-06f ? local.x / localScale.x : 0f,
                Math.Abs(localScale.y) > 1E-06f ? local.y / localScale.y : 0f,
                Math.Abs(localScale.z) > 1E-06f ? local.z / localScale.z : 0f);
        }

        public Vector3 InverseTransformDirection(Vector3 world) { return InverseRotate(world); }

        private Vector3 InverseRotate(Vector3 v)
        {
            // 共轭四元数旋转
            Quaternion q = rotation;
            Quaternion inv = new Quaternion(-q.x, -q.y, -q.z, q.w);
            return inv * v;
        }

        public void SetParent(Transform p, bool worldPositionStays) { parent = p; }

        public Transform Find(string childName)
        {
            if (string.IsNullOrEmpty(childName)) return null;
            foreach (GameObject go in RuntimeScene.GameObjects)
            {
                if (go != null && go.transform.parent == this && string.Equals(go.name, childName))
                    return go.transform;
            }
            return null;
        }
    }

    public class RectTransform : Transform
    {
        public Vector2 anchorMin = new Vector2(0.5f, 0.5f);
        public Vector2 anchorMax = new Vector2(0.5f, 0.5f);
        public Vector2 pivot = new Vector2(0.5f, 0.5f);
        public Vector2 anchoredPosition = Vector2.zero;
        public Vector2 sizeDelta = new Vector2(100f, 100f);
        // 仅仅用于全屏拉伸（anchorMin=0 / anchorMax=1）时清零，布局计算天然满足
        public Vector2 offsetMin { get; set; }
        public Vector2 offsetMax { get; set; }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject == null ? null : gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject == null ? null : gameObject.GetComponent<T>(); }
    }

    public class Behaviour : Component
    {
        public bool enabled = true;
    }

    public class MonoBehaviour : Behaviour
    {
        public MonoBehaviour() { RuntimeScene.RegisterBehaviour(this); }
    }

    public class GameObject : Object
    {
        internal readonly List<Component> components = new List<Component>();
        internal readonly RectTransform rectTransform;
        internal bool destroyed;
        private bool _active = true;

        public string tag = "Untagged";

        public Transform transform { get { return rectTransform; } }
        public bool activeSelf { get { return _active; } }
        public bool activeInHierarchy
        {
            get
            {
                GameObject g = this;
                while (g != null)
                {
                    if (g.destroyed || !g._active) return false;
                    Transform p = g.rectTransform.parent;
                    g = p == null ? null : p.gameObject;
                }
                return true;
            }
        }

        public GameObject(string name)
        {
            this.name = name ?? "";
            rectTransform = new RectTransform();
            rectTransform.gameObject = this;
            components.Add(rectTransform);
            RuntimeScene.Register(this);
        }

        public GameObject(string name, params Type[] types) : this(name)
        {
            if (types != null)
                foreach (Type t in types) AddComponent(t);
        }

        public void SetActive(bool value) { _active = value; }

        public T AddComponent<T>() where T : Component
        {
            return (T)AddComponent(typeof(T));
        }

        public Component AddComponent(Type type)
        {
            if (type == typeof(Transform) || type == typeof(RectTransform)) return rectTransform;
            Component c = (Component)Activator.CreateInstance(type);
            c.gameObject = this;
            components.Add(c);
            if (c is MonoBehaviour && activeInHierarchy) RuntimeScene.InvokeAwake((MonoBehaviour)c);
            return c;
        }

        internal void AttachExisting(Component c)
        {
            c.gameObject = this;
            components.Add(c);
        }

        public T GetComponent<T>() where T : class
        {
            foreach (Component c in components)
            {
                T t = c as T;
                if (t != null) return t;
            }
            return null;
        }

        public new static T FindObjectOfType<T>() where T : class { return Object.FindObjectOfType<T>(); }

        public static GameObject Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (GameObject go in RuntimeScene.GameObjects)
                if (go != null && go.activeInHierarchy && string.Equals(go.name, name)) return go;
            return null;
        }

        public static GameObject FindWithTag(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            foreach (GameObject go in RuntimeScene.GameObjects)
                if (go != null && go.activeInHierarchy && string.Equals(go.tag, tag)) return go;
            return null;
        }
    }

    // ==================== 纹理 / 精灵 / 渲染组件 ====================

    public enum TextureFormat { Alpha8, RGB24, RGBA32, ARGB32 }
    public enum FilterMode { Point, Bilinear, Trilinear }
    public enum TextureWrapMode { Repeat, Clamp, Mirror }

    public class Texture : Object { }

    public class Texture2D : Texture
    {
        public readonly int width;
        public readonly int height;
        public FilterMode filterMode = FilterMode.Bilinear;
        public TextureWrapMode wrapMode = TextureWrapMode.Repeat;

        internal Color32[] pixels;
        internal Bitmap bitmap;

        public Texture2D(int width, int height) : this(width, height, TextureFormat.RGBA32, false) { }

        public Texture2D(int width, int height, TextureFormat format, bool mipChain)
        {
            this.width = Math.Max(1, width);
            this.height = Math.Max(1, height);
            pixels = new Color32[this.width * this.height];
        }

        public Color[] GetPixels()
        {
            Color[] result = new Color[pixels.Length];
            for (int i = 0; i < pixels.Length; i++) result[i] = pixels[i];
            return result;
        }

        public void SetPixels(Color[] colors)
        {
            if (colors == null) return;
            EnsurePixels();
            int n = Math.Min(colors.Length, pixels.Length);
            for (int i = 0; i < n; i++) pixels[i] = colors[i];
        }

        public void SetPixels32(Color32[] colors)
        {
            if (colors == null) return;
            EnsurePixels();
            int n = Math.Min(colors.Length, pixels.Length);
            Array.Copy(colors, pixels, n);
        }

        public void Apply() { Apply(true); }

        public void Apply(bool updateMipmaps)
        {
            if (bitmap != null) { bitmap.Dispose(); bitmap = null; }
        }

        private void EnsurePixels()
        {
            if (pixels == null || pixels.Length != width * height) pixels = new Color32[width * height];
            if (bitmap != null) { bitmap.Dispose(); bitmap = null; }
        }

        /// <summary>把像素转成 GDI+ 位图（Unity 的 y 轴向上，这里翻转成屏幕方向）</summary>
        internal Bitmap GetBitmap()
        {
            if (bitmap != null) return bitmap;
            if (pixels == null) pixels = new Color32[width * height];

            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] buffer = new byte[width * height * 4];
                for (int y = 0; y < height; y++)
                {
                    int srcRow = (height - 1 - y) * width;
                    int dstRow = y * width;
                    for (int x = 0; x < width; x++)
                    {
                        Color32 c = pixels[srcRow + x];
                        int i = (dstRow + x) * 4;
                        buffer[i] = c.b;
                        buffer[i + 1] = c.g;
                        buffer[i + 2] = c.r;
                        buffer[i + 3] = c.a;
                    }
                }
                System.Runtime.InteropServices.Marshal.Copy(buffer, 0, data.Scan0, buffer.Length);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            bitmap = bmp;
            return bitmap;
        }
    }

    public class Sprite : Object
    {
        public Texture2D texture;
        public Rect rect;
        public Vector2 pivot = new Vector2(0.5f, 0.5f);
        public float pixelsPerUnit = 100f;

        public static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit)
        {
            Sprite s = new Sprite();
            s.texture = texture;
            s.rect = rect;
            s.pivot = pivot;
            s.pixelsPerUnit = pixelsPerUnit <= 0f ? 100f : pixelsPerUnit;
            return s;
        }
    }

    public class SpriteRenderer : Behaviour
    {
        public Sprite sprite;
        public Color color = Color.white;
        public int sortingOrder;
        public string sortingLayerName = "Default";
        public int sortingLayerID;
    }

    public enum CameraClearFlags { Skybox, Color, SolidColor = Color, Depth, Nothing }

    public class Camera : Behaviour
    {
        public bool orthographic;
        public float orthographicSize = 5f;
        public float fieldOfView = 60f;
        public CameraClearFlags clearFlags = CameraClearFlags.Skybox;
        public Color backgroundColor = new Color(0.19f, 0.30f, 0.47f, 1f);
        /// <summary>由场景文档（编辑器里的 Main Camera 节点）带入运行时的相机，仅在没有脚本相机时兜底</summary>
        internal bool isSceneCamera;

        public float aspect { get { return Screen.height <= 0 ? 1f : (float)Screen.width / Screen.height; } }
        public int pixelWidth { get { return Screen.width; } }
        public int pixelHeight { get { return Screen.height; } }

        /// <summary>
        /// 运行时主相机选择顺序：
        /// 1. 挂在 Player 层级下的相机（第一人称/第三人称绑定的玩家相机）
        /// 2. 脚本在运行时创建并标记 MainCamera 的相机
        /// 3. 运行时创建的其他相机
        /// 4. 场景文档自带的相机（兼容没有脚本相机的场景）
        /// 这样即使场景里残留旧的主相机，脚本激活的玩家相机也会拿到视角。
        /// </summary>
        public static Camera main
        {
            get
            {
                Camera playerCam = null;
                Camera runtimeMain = null;
                Camera runtimeAny = null;
                Camera sceneCam = null;
                foreach (GameObject go in RuntimeScene.GameObjects)
                {
                    if (go == null || !go.activeInHierarchy) continue;
                    foreach (Component c in go.components)
                    {
                        Camera cam = c as Camera;
                        if (cam == null || !cam.enabled) continue;
                        if (cam.isSceneCamera)
                        {
                            if (sceneCam == null) sceneCam = cam;
                            continue;
                        }
                        if (MonkeyIsUnderTag(go.transform, "Player"))
                        {
                            if (playerCam == null) playerCam = cam;
                        }
                        else if (go.tag == "MainCamera")
                        {
                            if (runtimeMain == null) runtimeMain = cam;
                        }
                        else if (runtimeAny == null)
                        {
                            runtimeAny = cam;
                        }
                    }
                }
                if (playerCam != null) return playerCam;
                if (runtimeMain != null) return runtimeMain;
                if (runtimeAny != null) return runtimeAny;
                return sceneCam;
            }
        }

        /// <summary>自身或任一父节点带有指定 tag</summary>
        private static bool MonkeyIsUnderTag(Transform transform, string tag)
        {
            for (Transform cur = transform; cur != null; cur = cur.parent)
            {
                if (cur.gameObject != null && cur.gameObject.tag == tag) return true;
            }
            return false;
        }
    }

    public class AudioListener : Behaviour { }

    public enum RenderMode { ScreenSpaceOverlay, ScreenSpaceCamera, WorldSpace }

    public class Canvas : Behaviour
    {
        public RenderMode renderMode = RenderMode.ScreenSpaceOverlay;
        public int sortingOrder;
    }

    // ==================== 输入 / 时间 / 屏幕 / 调试 ====================

    public enum KeyCode
    {
        None, Backspace, Tab, Return, Escape, Space, Delete,
        UpArrow, DownArrow, LeftArrow, RightArrow,
        A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
        Alpha0, Alpha1, Alpha2, Alpha3, Alpha4, Alpha5, Alpha6, Alpha7, Alpha8, Alpha9,
        LeftShift, RightShift, LeftControl, RightControl, LeftAlt, RightAlt,
        Home, End, PageUp, PageDown, Insert, F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12
    }

    public static class Input
    {
        internal static readonly HashSet<KeyCode> HeldKeys = new HashSet<KeyCode>();
        internal static readonly HashSet<KeyCode> DownKeys = new HashSet<KeyCode>();
        internal static readonly HashSet<KeyCode> UpKeys = new HashSet<KeyCode>();

        internal static readonly bool[] MouseHeld = new bool[3];
        internal static readonly bool[] MouseDown = new bool[3];
        internal static readonly bool[] MouseUp = new bool[3];
        internal static float MouseX, MouseY;
        internal static float MouseDeltaX, MouseDeltaY;
        internal static bool HasMousePosition;

        public static bool GetKey(KeyCode key) { return HeldKeys.Contains(key); }
        public static bool GetKeyDown(KeyCode key) { return DownKeys.Contains(key); }
        public static bool GetKeyUp(KeyCode key) { return UpKeys.Contains(key); }
        public static bool anyKeyDown { get { return DownKeys.Count > 0; } }

        public static Vector3 mousePosition { get { return new Vector3(MouseX, MouseY, 0f); } }

        public static bool GetMouseButton(int button)
        {
            return button >= 0 && button < 3 && MouseHeld[button];
        }

        public static bool GetMouseButtonDown(int button)
        {
            return button >= 0 && button < 3 && MouseDown[button];
        }

        public static bool GetMouseButtonUp(int button)
        {
            return button >= 0 && button < 3 && MouseUp[button];
        }

        /// <summary>兼容 Input.GetButton("Fire1") 这类写法</summary>
        public static bool GetButton(string name)
        {
            if (name == "Fire1") return GetMouseButton(0);
            if (name == "Fire2") return GetMouseButton(1);
            if (name == "Jump") return GetKey(KeyCode.Space);
            return false;
        }

        public static bool GetButtonDown(string name)
        {
            if (name == "Fire1") return GetMouseButtonDown(0);
            if (name == "Fire2") return GetMouseButtonDown(1);
            if (name == "Jump") return GetKeyDown(KeyCode.Space);
            return false;
        }

        public static bool GetButtonUp(string name)
        {
            if (name == "Fire1") return GetMouseButtonUp(0);
            if (name == "Fire2") return GetMouseButtonUp(1);
            if (name == "Jump") return GetKeyUp(KeyCode.Space);
            return false;
        }

        /// <summary>轴输入：Horizontal / Vertical / Mouse X / Mouse Y</summary>
        public static float GetAxis(string name)
        {
            float v = GetAxisRaw(name);
            return v;
        }

        public static float GetAxisRaw(string name)
        {
            switch (name)
            {
                case "Horizontal":
                    return (GetKey(KeyCode.D) || GetKey(KeyCode.RightArrow) ? 1f : 0f)
                         - (GetKey(KeyCode.A) || GetKey(KeyCode.LeftArrow) ? 1f : 0f);
                case "Vertical":
                    return (GetKey(KeyCode.W) || GetKey(KeyCode.UpArrow) ? 1f : 0f)
                         - (GetKey(KeyCode.S) || GetKey(KeyCode.DownArrow) ? 1f : 0f);
                case "Mouse X": return MouseDeltaX;
                case "Mouse Y": return MouseDeltaY;
                default: return 0f;
            }
        }

        internal static void Press(KeyCode key)
        {
            if (!HeldKeys.Contains(key)) DownKeys.Add(key);
            HeldKeys.Add(key);
        }

        internal static void Release(KeyCode key)
        {
            if (HeldKeys.Contains(key)) UpKeys.Add(key);
            HeldKeys.Remove(key);
        }

        /// <summary>鼠标位置/位移（由编辑器 Game 视图或 Player 窗口转发）</summary>
        internal static void SetMousePosition(float x, float y)
        {
            if (HasMousePosition)
            {
                MouseDeltaX = x - MouseX;
                MouseDeltaY = y - MouseY;
            }
            MouseX = x;
            MouseY = y;
            HasMousePosition = true;
        }

        /// <summary>
        /// 把鼠标基准点静默设到指定位置（不产生位移）。
        /// 宿主机把指针压回视口中心后调用，保证下一帧的位移是相对于中心计算的，
        /// 否则“移动 → 回中”会让下一次移动的位移量错位。
        /// </summary>
        internal static void SetMousePositionSilent(float x, float y)
        {
            MouseX = x;
            MouseY = y;
            MouseDeltaX = 0f;
            MouseDeltaY = 0f;
            HasMousePosition = true;
        }

        internal static void PressMouse(int button)
        {
            if (button < 0 || button > 2) return;
            if (!MouseHeld[button]) MouseDown[button] = true;
            MouseHeld[button] = true;
        }

        internal static void ReleaseMouse(int button)
        {
            if (button < 0 || button > 2) return;
            if (MouseHeld[button]) MouseUp[button] = true;
            MouseHeld[button] = false;
        }

        internal static void EndFrame()
        {
            DownKeys.Clear();
            UpKeys.Clear();
            for (int i = 0; i < 3; i++) { MouseDown[i] = false; MouseUp[i] = false; }
            MouseDeltaX = 0f;
            MouseDeltaY = 0f;
        }

        internal static void ResetAll()
        {
            HeldKeys.Clear();
            DownKeys.Clear();
            UpKeys.Clear();
            for (int i = 0; i < 3; i++) { MouseHeld[i] = false; MouseDown[i] = false; MouseUp[i] = false; }
            MouseX = MouseY = 0f;
            MouseDeltaX = MouseDeltaY = 0f;
            HasMousePosition = false;
        }
    }

    public static class Time
    {
        public static float deltaTime;
        public static float time;
        public static float timeScale = 1f;
        public static float fixedDeltaTime = 0.02f;
        public static float unscaledDeltaTime { get { return deltaTime; } }
        public static float unscaledTime { get { return time; } }
    }

    public static class Screen
    {
        public static int width = 800;
        public static int height = 600;
    }

    public static class Application
    {
        public static int targetFrameRate = 60;
        public static void Quit() { }
    }

    public static class Debug
    {
        internal static Action<string> Logger;

        public static void Log(object message) { Emit("LOG", message); }
        public static void LogWarning(object message) { Emit("WARN", message); }
        public static void LogError(object message) { Emit("ERROR", message); }
        public static void LogFormat(string format, params object[] args) { Emit("LOG", string.Format(format, args)); }
        public static void LogWarningFormat(string format, params object[] args) { Emit("WARN", string.Format(format, args)); }
        public static void LogErrorFormat(string format, params object[] args) { Emit("ERROR", string.Format(format, args)); }

        private static void Emit(string level, object message)
        {
            if (Logger == null) return;
            Logger("[" + level + "] " + Convert.ToString(message));
        }
    }

    public static class Resources
    {
        public static T GetBuiltinResource<T>(string path) where T : class
        {
            if (typeof(T) == typeof(Font)) return (T)(object)new Font("Microsoft YaHei", 16);
            return null;
        }
    }

    public class Font : Object
    {
        public string family;
        public int fontSize;

        public Font(string family, int size)
        {
            this.family = string.IsNullOrEmpty(family) ? "Microsoft YaHei" : family;
            fontSize = size;
        }

        public static Font CreateDynamicFontFromOSFont(string fontname, int size)
        {
            return new Font(ResolveFamily(new string[] { fontname }), size);
        }

        public static Font CreateDynamicFontFromOSFont(string[] fontnames, int size)
        {
            return new Font(ResolveFamily(fontnames), size);
        }

        private static string ResolveFamily(string[] names)
        {
            if (names != null)
            {
                foreach (string n in names)
                {
                    if (string.IsNullOrEmpty(n)) continue;
                    try
                    {
                        using (FontFamily ff = new FontFamily(n)) return n;
                    }
                    catch { }
                }
            }
            return "Microsoft YaHei";
        }
    }

    // ==================== 特性（仅供脚本编译通过，不影响运行） ====================

    [AttributeUsage(AttributeTargets.Field)]
    public class HeaderAttribute : Attribute
    {
        public HeaderAttribute(string header) { }
    }

    public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad, AfterAssembliesLoaded, BeforeSplashScreen }

    [AttributeUsage(AttributeTargets.Method)]
    public class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute() { }
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType) { }
    }

    [AttributeUsage(AttributeTargets.Field)]
    public class SerializeField : Attribute { }

    // ==================== 运行时场景管理 ====================

    public static class RuntimeScene
    {
        internal static readonly List<GameObject> GameObjects = new List<GameObject>();
        internal static readonly List<MonoBehaviour> Behaviours = new List<MonoBehaviour>();
        private static readonly HashSet<MonoBehaviour> Started = new HashSet<MonoBehaviour>();

        public static void Reset()
        {
            GameObjects.Clear();
            Behaviours.Clear();
            Started.Clear();
            Input.ResetAll();
            Cursor.ResetAll();
            Time.deltaTime = 0f;
            Time.time = 0f;
            Debug.Logger = null;
        }

        internal static void Register(GameObject go) { GameObjects.Add(go); }
        internal static void RegisterBehaviour(MonoBehaviour b) { Behaviours.Add(b); }

        public static void InvokeAwake(MonoBehaviour b) { InvokeMethod(b, "Awake"); }

        internal static void InvokeMethod(MonoBehaviour b, string method)
        {
            if (b == null) return;
            MethodInfo m = b.GetType().GetMethod(method,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, Type.EmptyTypes, null);
            if (m != null) m.Invoke(b, null);
        }

        public static bool IsRunning(MonoBehaviour b)
        {
            return b != null && b.gameObject != null && b.gameObject.activeInHierarchy && b.enabled;
        }

        /// <summary>推进一帧：先补齐 Start，再统一执行 Update</summary>
        public static void Tick(float deltaTime)
        {
            Time.deltaTime = deltaTime * Time.timeScale;
            MonoBehaviour[] snapshot = Behaviours.ToArray();

            foreach (MonoBehaviour b in snapshot)
            {
                if (!IsRunning(b) || Started.Contains(b)) continue;
                InvokeMethod(b, "Start");
                Started.Add(b);
            }
            foreach (MonoBehaviour b in snapshot)
            {
                if (!IsRunning(b) || !Started.Contains(b)) continue;
                InvokeMethod(b, "Update");
            }

            Time.time += Time.deltaTime;
        }

        /// <summary>销毁 GameObject 或组件（脚本里 Destroy(...) 的运行时实现）</summary>
        internal static void DestroyObject(Object obj)
        {
            if (obj == null) return;

            GameObject go = obj as GameObject;
            if (go != null)
            {
                DestroyObjectTree(go);
                return;
            }

            Component component = obj as Component;
            if (component != null && component.gameObject != null)
            {
                component.gameObject.components.Remove(component);
                MonoBehaviour behaviour = component as MonoBehaviour;
                if (behaviour != null) Behaviours.Remove(behaviour);
            }
        }

        private static void DestroyObjectTree(GameObject root)
        {
            if (root == null) return;
            List<GameObject> remove = new List<GameObject>();
            foreach (GameObject go in GameObjects)
            {
                GameObject current = go;
                while (current != null)
                {
                    if (current == root) { remove.Add(go); break; }
                    Transform p = current.rectTransform.parent;
                    current = p == null ? null : p.gameObject;
                }
            }
            foreach (GameObject go in remove)
            {
                go.destroyed = true;
                GameObjects.Remove(go);
                foreach (Component c in go.components)
                {
                    MonoBehaviour behaviour = c as MonoBehaviour;
                    if (behaviour != null) Behaviours.Remove(behaviour);
                }
            }
        }

        /// <summary>执行脚本里的 [RuntimeInitializeOnLoadMethod]（例如俄罗斯方块的自动挂载）</summary>
        public static void RunRuntimeInitialize(Assembly assembly)
        {
            if (assembly == null) return;
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex)
            {
                List<Type> partial = new List<Type>();
                if (ex.Types != null)
                    foreach (Type t in ex.Types) if (t != null) partial.Add(t);
                types = partial.ToArray();
            }
            foreach (Type type in types)
            {
                foreach (MethodInfo m in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    object[] attrs = m.GetCustomAttributes(typeof(RuntimeInitializeOnLoadMethodAttribute), false);
                    if (attrs == null || attrs.Length == 0) continue;
                    try { m.Invoke(null, null); }
                    catch { }
                }
            }
        }
    }

    // ==================== GDI+ 渲染 ====================

    /// <summary>把运行时场景（SpriteRenderer + ScreenSpaceOverlay Canvas）画到 Game 视图</summary>
    public static class RuntimeRender
    {
        private static readonly Dictionary<string, System.Drawing.Font> FontCache =
            new Dictionary<string, System.Drawing.Font>(StringComparer.Ordinal);

        public static void Render(Graphics g, Rectangle view)
        {
            Camera cam = Camera.main;

            Color bg = new Color(0.07f, 0.075f, 0.09f, 1f);
            bool fillByCamera = cam != null && cam.enabled && cam.clearFlags == CameraClearFlags.SolidColor;
            if (fillByCamera) bg = cam.backgroundColor;
            using (SolidBrush brush = new SolidBrush(ToDrawing(bg)))
                g.FillRectangle(brush, view);

            // 相机启用时都走 3D 网格渲染；正交相机在渲染器内部按正交投影处理（与 2D 精灵的 PPU 一致）
            if (cam != null && cam.enabled)
                RuntimeRender3D.Render(g, view, cam, bg);
            DrawSprites(g, view, cam);
            DrawCanvases(g, view);
        }

        // ---------- 2D 世界（SpriteRenderer） ----------

        private static void DrawSprites(Graphics g, Rectangle view, Camera cam)
        {
            float camX = 0f, camY = 0f;
            if (cam != null && cam.transform != null)
            {
                camX = cam.transform.position.x;
                camY = cam.transform.position.y;
            }
            float ppu = cam != null && cam.orthographic && cam.orthographicSize > 0.0001f
                ? view.Height / (2f * cam.orthographicSize)
                : 40f;

            List<SpriteRenderer> list = new List<SpriteRenderer>();
            foreach (GameObject go in RuntimeScene.GameObjects)
            {
                if (!go.activeInHierarchy) continue;
                foreach (Component c in go.components)
                {
                    SpriteRenderer sr = c as SpriteRenderer;
                    if (sr != null && sr.enabled && sr.sprite != null && sr.sprite.texture != null) list.Add(sr);
                }
            }
            list.Sort((a, b) => a.sortingOrder.CompareTo(b.sortingOrder));

            foreach (SpriteRenderer sr in list)
            {
                Sprite sp = sr.sprite;
                Transform tr = sr.transform;
                float w = sp.rect.width / sp.pixelsPerUnit * tr.localScale.x * ppu;
                float h = sp.rect.height / sp.pixelsPerUnit * tr.localScale.y * ppu;
                if (w <= 0f || h <= 0f) continue;

                float cx = view.Left + view.Width * 0.5f + (tr.position.x - camX) * ppu;
                float cy = view.Top + view.Height * 0.5f - (tr.position.y - camY) * ppu;
                RectangleF dest = new RectangleF(cx - w * 0.5f, cy - h * 0.5f, w, h);
                DrawTexture(g, sp.texture, dest, sr.color);
            }
        }

        // ---------- UI Canvas ----------

        private static void DrawCanvases(Graphics g, Rectangle view)
        {
            List<KeyValuePair<int, Canvas>> canvases = new List<KeyValuePair<int, Canvas>>();
            foreach (GameObject go in RuntimeScene.GameObjects)
            {
                if (!go.activeInHierarchy) continue;
                foreach (Component c in go.components)
                {
                    Canvas canvas = c as Canvas;
                    if (canvas != null && canvas.enabled && canvas.renderMode == RenderMode.ScreenSpaceOverlay)
                        canvases.Add(new KeyValuePair<int, Canvas>(canvas.sortingOrder, canvas));
                }
            }
            canvases.Sort((a, b) => a.Key.CompareTo(b.Key));

            foreach (KeyValuePair<int, Canvas> item in canvases)
            {
                Canvas canvas = item.Value;
                GameObject canvasGo = canvas.gameObject;
                float scale = 1f;

                UnityEngine.UI.CanvasScaler scaler = canvasGo.GetComponent<UnityEngine.UI.CanvasScaler>();
                if (scaler != null && scaler.uiScaleMode == UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize)
                {
                    float rw = Math.Max(1f, scaler.referenceResolution.x);
                    float rh = Math.Max(1f, scaler.referenceResolution.y);
                    float match = Mathf.Clamp01(scaler.matchWidthOrHeight);
                    scale = (float)(Math.Pow(view.Width / rw, 1f - match) * Math.Pow(view.Height / rh, match));
                    if (scale <= 0.0001f) scale = 1f;
                }

                RectangleF root = new RectangleF(view.Left, view.Top, view.Width, view.Height);
                DrawChildren(g, canvasGo.transform, root, scale);
            }
        }

        private static void DrawChildren(Graphics g, Transform parent, RectangleF parentRect, float scale)
        {
            foreach (GameObject go in RuntimeScene.GameObjects)
            {
                if (go == null || !go.activeInHierarchy) continue;
                if (go.transform.parent != parent) continue;
                DrawElement(g, go, parentRect, scale);
            }
        }

        private static void DrawElement(Graphics g, GameObject go, RectangleF parentRect, float scale)
        {
            RectTransform rt = go.transform as RectTransform;
            if (rt == null) return;
            RectangleF rect = Layout(rt, parentRect, scale);

            UnityEngine.UI.Text text = go.GetComponent<UnityEngine.UI.Text>();
            if (text != null && text.enabled)
            {
                DrawText(g, text, rect, scale);
            }
            else
            {
                UnityEngine.UI.RawImage raw = go.GetComponent<UnityEngine.UI.RawImage>();
                if (raw != null && raw.enabled && raw.texture != null)
                {
                    DrawTexture(g, raw.texture, rect, raw.color);
                }
                else
                {
                    UnityEngine.UI.Image image = go.GetComponent<UnityEngine.UI.Image>();
                    if (image != null && image.enabled && image.color.a > 0.001f)
                    {
                        using (SolidBrush brush = new SolidBrush(ToDrawing(image.color)))
                            g.FillRectangle(brush, rect);
                    }
                }
            }

            DrawChildren(g, go.transform, rect, scale);
        }

        /// <summary>按 Unity RectTransform 的锚点规则计算屏幕矩形（像素，y 向下）</summary>
        private static RectangleF Layout(RectTransform rt, RectangleF parent, float scale)
        {
            float pw = parent.Width;
            float ph = parent.Height;

            float spanX = rt.anchorMax.x - rt.anchorMin.x;
            float spanY = rt.anchorMax.y - rt.anchorMin.y;
            float w = spanX * pw + rt.sizeDelta.x * scale;
            float h = spanY * ph + rt.sizeDelta.y * scale;

            float xRef = parent.Left + (rt.anchorMin.x + rt.anchorMax.x) * 0.5f * pw;
            float yRef = parent.Top + (1f - (rt.anchorMin.y + rt.anchorMax.y) * 0.5f) * ph;

            float x = xRef + rt.anchoredPosition.x * scale - rt.pivot.x * w;
            float pivotScreenY = yRef - rt.anchoredPosition.y * scale;
            float y = pivotScreenY - (1f - rt.pivot.y) * h;

            return new RectangleF(x, y, w, h);
        }

        private static void DrawText(Graphics g, UnityEngine.UI.Text text, RectangleF rect, float scale)
        {
            if (string.IsNullOrEmpty(text.text) || rect.Width <= 0f || rect.Height <= 0f) return;

            float px = Math.Max(1f, text.fontSize * scale);
            string family = text.font == null ? "Microsoft YaHei" : text.font.family;
            System.Drawing.Font font = GetFont(family, px);
            if (font == null) return;

            string[] lines = text.text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            float lineHeight = px * Math.Max(1f, text.lineSpacing);
            float totalHeight = lines.Length * lineHeight;

            float top;
            switch (text.alignment)
            {
                case UnityEngine.UI.TextAnchor.MiddleLeft:
                case UnityEngine.UI.TextAnchor.MiddleCenter:
                case UnityEngine.UI.TextAnchor.MiddleRight:
                    top = rect.Top + (rect.Height - totalHeight) * 0.5f;
                    break;
                case UnityEngine.UI.TextAnchor.LowerLeft:
                case UnityEngine.UI.TextAnchor.LowerCenter:
                case UnityEngine.UI.TextAnchor.LowerRight:
                    top = rect.Bottom - totalHeight;
                    break;
                default:
                    top = rect.Top;
                    break;
            }

            StringAlignment align = StringAlignment.Near;
            if (text.alignment == UnityEngine.UI.TextAnchor.UpperCenter
                || text.alignment == UnityEngine.UI.TextAnchor.MiddleCenter
                || text.alignment == UnityEngine.UI.TextAnchor.LowerCenter)
                align = StringAlignment.Center;
            else if (text.alignment == UnityEngine.UI.TextAnchor.UpperRight
                || text.alignment == UnityEngine.UI.TextAnchor.MiddleRight
                || text.alignment == UnityEngine.UI.TextAnchor.LowerRight)
                align = StringAlignment.Far;

            using (SolidBrush brush = new SolidBrush(ToDrawing(text.color)))
            using (StringFormat fmt = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip))
            {
                fmt.Alignment = align;
                fmt.LineAlignment = StringAlignment.Center;
                for (int i = 0; i < lines.Length; i++)
                {
                    RectangleF lineRect = new RectangleF(rect.Left, top + i * lineHeight, rect.Width, lineHeight);
                    g.DrawString(lines[i], font, brush, lineRect, fmt);
                }
            }
        }

        private static System.Drawing.Font GetFont(string family, float pixelSize)
        {
            string key = family + "|" + Math.Round(pixelSize).ToString(System.Globalization.CultureInfo.InvariantCulture);
            System.Drawing.Font font;
            if (FontCache.TryGetValue(key, out font)) return font;

            if (string.IsNullOrEmpty(family) || family.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase))
                family = "Microsoft YaHei";
            try { font = new System.Drawing.Font(family, pixelSize, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel); }
            catch
            {
                try { font = new System.Drawing.Font("Microsoft YaHei", pixelSize, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel); }
                catch
                {
                    try { font = new System.Drawing.Font("Arial", pixelSize, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel); }
                    catch { return null; }
                }
            }
            FontCache[key] = font;
            return font;
        }

        private static void DrawTexture(Graphics g, Texture texture, RectangleF dest, Color tint)
        {
            Texture2D tex = texture as Texture2D;
            if (tex == null || dest.Width < 1f || dest.Height < 1f) return;
            Bitmap bmp = tex.GetBitmap();
            if (bmp == null) return;

            ColorMatrix matrix = new ColorMatrix(new float[][]
            {
                new float[] { tint.r, 0f, 0f, 0f, 0f },
                new float[] { 0f, tint.g, 0f, 0f, 0f },
                new float[] { 0f, 0f, tint.b, 0f, 0f },
                new float[] { 0f, 0f, 0f, tint.a, 0f },
                new float[] { 0f, 0f, 0f, 0f, 1f }
            });

            InterpolationMode oldMode = g.InterpolationMode;
            using (ImageAttributes attrs = new ImageAttributes())
            {
                attrs.SetColorMatrix(matrix);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                try
                {
                    g.DrawImage(bmp, Rectangle.Round(dest), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, attrs);
                }
                finally
                {
                    g.InterpolationMode = oldMode;
                }
            }
        }

        private static System.Drawing.Color ToDrawing(Color c)
        {
            return System.Drawing.Color.FromArgb(
                (int)(Mathf.Clamp01(c.a) * 255f),
                (int)(Mathf.Clamp01(c.r) * 255f),
                (int)(Mathf.Clamp01(c.g) * 255f),
                (int)(Mathf.Clamp01(c.b) * 255f));
        }
    }
}

namespace UnityEngine.UI
{
    public class Graphic : Behaviour
    {
        public Color color = Color.white;
        public bool raycastTarget = true;
        public RectTransform rectTransform { get { return gameObject == null ? null : gameObject.transform as RectTransform; } }
    }

    public class Image : Graphic
    {
        public Sprite sprite;
    }

    public class RawImage : Graphic
    {
        public Texture texture;
    }

    public enum TextAnchor
    {
        UpperLeft, UpperCenter, UpperRight,
        MiddleLeft, MiddleCenter, MiddleRight,
        LowerLeft, LowerCenter, LowerRight
    }

    public enum HorizontalWrapMode { Wrap, Overflow }
    public enum VerticalWrapMode { Truncate, Overflow }

    public class Text : Graphic
    {
        public string text = "";
        public Font font;
        public int fontSize = 14;
        public TextAnchor alignment = TextAnchor.UpperLeft;
        public float lineSpacing = 1f;
        public HorizontalWrapMode horizontalOverflow = HorizontalWrapMode.Wrap;
        public VerticalWrapMode verticalOverflow = VerticalWrapMode.Truncate;
    }

    public class CanvasScaler : Behaviour
    {
        public enum ScaleMode { ConstantPixelSize, ScaleWithScreenSize, ConstantPhysicalSize }
        public enum ScreenMatchMode { MatchWidthOrHeight, Expand, Shrink }

        public ScaleMode uiScaleMode = ScaleMode.ConstantPixelSize;
        public ScreenMatchMode screenMatchMode = ScreenMatchMode.MatchWidthOrHeight;
        public Vector2 referenceResolution = new Vector2(800f, 600f);
        public float matchWidthOrHeight = 0f;
    }

    public class GraphicRaycaster : Behaviour { }
}
