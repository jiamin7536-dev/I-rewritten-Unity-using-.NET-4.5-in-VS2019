using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

// ============================================================================
// 3D 运行时扩展（纯 C# / GDI+ 软件渲染）
// ----------------------------------------------------------------------------
// 在原有 2D 精灵 + UI 运行时之上补充做 3D 第一人称游戏所需的最小能力：
//   · Quaternion / Transform 旋转（写在 UnityShim.cs 的 Transform 上）
//   · Mesh + MeshFilter + MeshRenderer（立方体 / 公告板四边形）
//   · BoxCollider + Physics.Raycast（AABB 射线检测）
//   · Cursor（鼠标锁定状态）+ Input 鼠标输入（写在 UnityShim.cs 的 Input 上）
//   · AudioClip / AudioSource（内存 WAV + winmm PlaySound，可多线程叠加）
//   · RuntimeRender3D：透视投影 + 近裁剪 + 背面剔除 + 平面着色 + 距离雾 + 画家排序
// 所有类型都在 UnityEngine 命名空间下，玩家脚本像写 Unity 脚本一样直接使用。
// ============================================================================

namespace UnityEngine
{
    // ==================== 四元数 ====================

    public struct Quaternion
    {
        public float x, y, z, w;

        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }

        public static Quaternion identity { get { return new Quaternion(0f, 0f, 0f, 1f); } }

        /// <summary>与 Unity 一致的 Z-X-Y 欧拉角顺序（角度制）</summary>
        public static Quaternion Euler(float x, float y, float z)
        {
            float rx = x * Mathf.Deg2Rad * 0.5f;
            float ry = y * Mathf.Deg2Rad * 0.5f;
            float rz = z * Mathf.Deg2Rad * 0.5f;

            Quaternion qx = new Quaternion((float)Math.Sin(rx), 0f, 0f, (float)Math.Cos(rx));
            Quaternion qy = new Quaternion(0f, (float)Math.Sin(ry), 0f, (float)Math.Cos(ry));
            Quaternion qz = new Quaternion(0f, 0f, (float)Math.Sin(rz), (float)Math.Cos(rz));

            return qy * qx * qz;
        }

        public static Quaternion Euler(Vector3 euler) { return Euler(euler.x, euler.y, euler.z); }

        public static Quaternion AngleAxis(float angle, Vector3 axis)
        {
            Vector3 n = axis.normalized;
            float half = angle * Mathf.Deg2Rad * 0.5f;
            float s = (float)Math.Sin(half);
            return new Quaternion(n.x * s, n.y * s, n.z * s, (float)Math.Cos(half));
        }

        public static Quaternion operator *(Quaternion a, Quaternion b)
        {
            return new Quaternion(
                a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
                a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
                a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
                a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
        }

        /// <summary>用四元数旋转向量</summary>
        public static Vector3 operator *(Quaternion q, Vector3 v)
        {
            float ix = q.w * v.x + q.y * v.z - q.z * v.y;
            float iy = q.w * v.y + q.z * v.x - q.x * v.z;
            float iz = q.w * v.z + q.x * v.y - q.y * v.x;
            float iw = -q.x * v.x - q.y * v.y - q.z * v.z;

            return new Vector3(
                ix * q.w + iw * -q.x + iy * -q.z - iz * -q.y,
                iy * q.w + iw * -q.y + iz * -q.x - ix * -q.z,
                iz * q.w + iw * -q.z + ix * -q.y - iy * -q.x);
        }

        public Vector3 eulerAngles
        {
            get
            {
                // 旋转矩阵元素回推欧拉角（Z-X-Y 顺序，与 Unity 展示一致）
                float xx = x * x, yy = y * y, zz = z * z, xy = x * y, xz = x * z, yz = y * z, wx = w * x, wy = w * y, wz = w * z;

                float m00 = 1f - 2f * (yy + zz);
                float m01 = 2f * (xy - wz);
                float m02 = 2f * (xz + wy);
                float m12 = 2f * (yz - wx);
                float m22 = 1f - 2f * (xx + yy);

                float sinX = -m12;
                if (sinX > 1f) sinX = 1f;
                if (sinX < -1f) sinX = -1f;

                float rxp = (float)Math.Asin(sinX);
                float ryp = (float)Math.Atan2(m02, m22);
                float rzp = (float)Math.Atan2(m01, m00);

                return new Vector3(rxp * Mathf.Rad2Deg, ryp * Mathf.Rad2Deg, rzp * Mathf.Rad2Deg);
            }
        }

        public Vector3 euler { get { return eulerAngles; } }

        public static float Dot(Quaternion a, Quaternion b) { return a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w; }

        public Vector3 forward { get { return this * new Vector3(0f, 0f, 1f); } }

        public override string ToString() { return "(" + x + ", " + y + ", " + z + ", " + w + ")"; }
    }

    // ==================== 网格 ====================

    /// <summary>内置网格（立方体 / 球体 / 胶囊体 / 圆柱体 / 平面 / 四边形），用于运行时软件渲染</summary>
    public class Mesh : Object
    {
        internal enum Kind { Cube, Quad, Sphere, Capsule, Cylinder, Plane, Custom }
        internal Kind kind;

        /// <summary>自定义三角网格（导入的 FBX 等）：局部空间顶点，每 3 个 float 一个点</summary>
        internal float[] vertices;
        internal int[] triangles;
        /// <summary>顶点法线（与 vertices 对齐，可能为 null，为 null 时按面法线着色）</summary>
        internal float[] normals;
        /// <summary>每个三角面使用的材质下标（对应 materialColors，-1 表示沿用节点材质）</summary>
        internal int[] triangleMaterials;
        /// <summary>导入模型自带的材质颜色（纯色 + 透明度）</summary>
        internal Color[] materialColors;
        /// <summary>导入模型自带的自发光颜色</summary>
        internal Color[] materialEmissive;

        /// <summary>是否带有可用的逐面材质（FBX 里解析出的纯色材质）</summary>
        public bool hasImportedMaterials
        {
            get
            {
                return materialColors != null && materialColors.Length > 0
                    && triangleMaterials != null && triangleMaterials.Length > 0;
            }
        }

        /// <summary>用三角网格数据创建运行时网格（导入的模型使用）</summary>
        public static Mesh CreateFromTriangles(string name, float[] verts, int[] tris, float[] norms)
        {
            return CreateFromTriangles(name, verts, tris, norms, null, null, null);
        }

        /// <summary>用三角网格数据 + 逐面材质创建运行时网格（导入的模型使用）</summary>
        public static Mesh CreateFromTriangles(string name, float[] verts, int[] tris, float[] norms,
            int[] triMaterials, Color[] matColors, Color[] matEmissive)
        {
            return new Mesh
            {
                name = string.IsNullOrEmpty(name) ? "ImportedMesh" : name,
                kind = Kind.Custom,
                vertices = verts,
                triangles = tris,
                normals = norms,
                triangleMaterials = triMaterials,
                materialColors = matColors,
                materialEmissive = matEmissive
            };
        }

        public static Mesh CreateCube() { return new Mesh { name = "Cube", kind = Kind.Cube }; }
        public static Mesh CreateQuad() { return new Mesh { name = "Quad", kind = Kind.Quad }; }
        public static Mesh CreateSphere() { return new Mesh { name = "Sphere", kind = Kind.Sphere }; }
        public static Mesh CreateCapsule() { return new Mesh { name = "Capsule", kind = Kind.Capsule }; }
        public static Mesh CreateCylinder() { return new Mesh { name = "Cylinder", kind = Kind.Cylinder }; }
        public static Mesh CreatePlane() { return new Mesh { name = "Plane", kind = Kind.Plane }; }

        private static Mesh _cube, _quad, _sphere, _capsule, _cylinder, _plane;

        public static Mesh cube { get { return _cube ?? (_cube = CreateCube()); } }
        public static Mesh quad { get { return _quad ?? (_quad = CreateQuad()); } }
        public static Mesh sphere { get { return _sphere ?? (_sphere = CreateSphere()); } }
        public static Mesh capsule { get { return _capsule ?? (_capsule = CreateCapsule()); } }
        public static Mesh cylinder { get { return _cylinder ?? (_cylinder = CreateCylinder()); } }
        public static Mesh plane { get { return _plane ?? (_plane = CreatePlane()); } }
    }

    public class MeshFilter : Behaviour
    {
        /// <summary>为空时按立方体渲染</summary>
        public Mesh mesh;
    }

    /// <summary>纯色软件渲染的网格渲染器（无贴图库，但支持材质参数：金属度 / 光滑度 / 自发光 / 渲染模式）</summary>
    public class MeshRenderer : Behaviour
    {
        public Color color = Color.white;
        /// <summary>始终面向相机（粒子 / 特效 / 广告牌）</summary>
        public bool billboard;
        /// <summary>双面可见（四边形特效）</summary>
        public bool doubleSided;
        /// <summary>不参与光照（自发光特效）</summary>
        public bool unlit;
        /// <summary>阴影投射：Off / On / Two Sided / Shadows Only</summary>
        public string castShadows = "On";
        /// <summary>材质金属度（0~1）：提高高光强度、削弱漫反射</summary>
        public float metallic;
        /// <summary>材质光滑度（0~1）：控制高光收敛程度</summary>
        public float smoothness = 0.5f;
        /// <summary>材质自发光开关与颜色</summary>
        public bool emission;
        public Color emissionColor = Color.black;
        /// <summary>材质渲染模式：Opaque / Cutout / Fade / Transparent</summary>
        public string renderingMode = "Opaque";
        /// <summary>Albedo 贴图（存在时按面片采样贴图颜色，替代纯色）</summary>
        public System.Drawing.Bitmap texture;
        /// <summary>贴图平铺密度（世界单位 → UV 的缩放）</summary>
        public float textureTiling = 1f;
        /// <summary>使用导入模型自带的逐面材质颜色（节点材质为 Default-Material 时开启）</summary>
        public bool useImportedMaterials;
    }

    // ==================== 物理（AABB 射线检测） ====================

    public struct Ray
    {
        public Vector3 origin;
        public Vector3 direction;

        public Ray(Vector3 origin, Vector3 direction)
        {
            this.origin = origin;
            this.direction = direction;
        }

        public Vector3 GetPoint(float distance) { return origin + direction * distance; }

        public override string ToString() { return "Origin: " + origin + ", Dir: " + direction; }
    }

    public struct RaycastHit
    {
        public Vector3 point;
        public Vector3 normal;
        public float distance;
        public BoxCollider collider;
        public Transform transform;
        public GameObject gameObject { get { return transform == null ? null : transform.gameObject; } }
    }

    public class BoxCollider : Behaviour
    {
        public Vector3 center;
        public Vector3 size = Vector3.one;
        public bool isTrigger;
    }

    public static class Physics
    {
        /// <summary>对所有启用的 BoxCollider 做 AABB 射线检测，返回最近命中</summary>
        public static bool Raycast(Ray ray, out RaycastHit hit) { return Raycast(ray, out hit, float.MaxValue); }

        public static bool Raycast(Ray ray, out RaycastHit hit, float maxDistance)
        {
            hit = new RaycastHit();
            Vector3 dir = ray.direction;
            float len = dir.magnitude;
            if (len < 1E-06f) return false;
            dir = dir * (1f / len);

            bool found = false;
            float best = maxDistance;

            foreach (GameObject go in RuntimeScene.GameObjects)
            {
                if (go == null || !go.activeInHierarchy) continue;
                BoxCollider box = null;
                foreach (Component c in go.components)
                {
                    BoxCollider bc = c as BoxCollider;
                    if (bc != null && bc.enabled) { box = bc; break; }
                }
                if (box == null) continue;

                Vector3 scale = go.transform.localScale;
                Vector3 center = go.transform.position + box.center;
                Vector3 half = new Vector3(
                    Math.Abs(box.size.x * scale.x) * 0.5f,
                    Math.Abs(box.size.y * scale.y) * 0.5f,
                    Math.Abs(box.size.z * scale.z) * 0.5f);
                if (half.x < 1E-05f || half.y < 1E-05f || half.z < 1E-05f) continue;

                Vector3 min = center - half;
                Vector3 max = center + half;

                float tmin, tmax, tnear = 0f, tfar = best;
                int axis = -1;
                bool miss = false;

                for (int a = 0; a < 3 && !miss; a++)
                {
                    float o = a == 0 ? ray.origin.x : (a == 1 ? ray.origin.y : ray.origin.z);
                    float d = a == 0 ? dir.x : (a == 1 ? dir.y : dir.z);
                    float lo = a == 0 ? min.x : (a == 1 ? min.y : min.z);
                    float hi = a == 0 ? max.x : (a == 1 ? max.y : max.z);

                    if (Math.Abs(d) < 1E-07f)
                    {
                        if (o < lo || o > hi) miss = true;
                        continue;
                    }

                    tmin = (lo - o) / d;
                    tmax = (hi - o) / d;
                    if (tmin > tmax) { float tmp = tmin; tmin = tmax; tmax = tmp; }
                    if (tmin > tnear) { tnear = tmin; axis = a; }
                    if (tmax < tfar) tfar = tmax;
                    if (tnear > tfar) miss = true;
                }

                if (miss || axis < 0 || tnear < 0f || tnear >= best) continue;

                Vector3 normal = new Vector3(
                    axis == 0 ? (dir.x > 0f ? -1f : 1f) : 0f,
                    axis == 1 ? (dir.y > 0f ? -1f : 1f) : 0f,
                    axis == 2 ? (dir.z > 0f ? -1f : 1f) : 0f);

                best = tnear;
                found = true;
                hit.distance = tnear;
                hit.point = ray.origin + dir * tnear;
                hit.normal = normal;
                hit.collider = box;
                hit.transform = go.transform;
            }

            return found;
        }
    }

    // ==================== 光标 ====================

    public enum CursorLockMode { None, Locked, Confined }

    public static class Cursor
    {
        public static CursorLockMode lockState = CursorLockMode.None;
        public static bool visible = true;

        internal static void ResetAll()
        {
            lockState = CursorLockMode.None;
            visible = true;
        }
    }

    // ==================== 音频（内存 WAV + winmm） ====================

    public class AudioClip : Object
    {
        public int frequency = 22050;
        public int channels = 1;
        internal float[] samples = new float[0];

        public float length { get { return frequency <= 0 ? 0f : samples.Length / (float)frequency; } }

        public static AudioClip Create(string name, int lengthSamples, int channels, int frequency, bool stream)
        {
            AudioClip clip = new AudioClip();
            clip.name = name;
            clip.frequency = Mathf.Max(4000, frequency);
            clip.channels = Mathf.Max(1, channels);
            clip.samples = new float[Mathf.Max(1, lengthSamples)];
            return clip;
        }

        public bool SetData(float[] data, int offsetSamples)
        {
            if (data == null) return false;
            if (samples.Length < data.Length) samples = new float[data.Length];
            Array.Copy(data, 0, samples, Math.Max(0, offsetSamples), data.Length);
            return true;
        }
    }

    /// <summary>用一个后台线程调用 winmm PlaySound 播放内存 WAV，可与其他声音叠加</summary>
    public class AudioSource : Behaviour
    {
        public AudioClip clip;
        public float volume = 1f;
        public bool loop;

        public void Play() { PlayOneShot(clip, volume); }

        public void PlayOneShot(AudioClip oneShot) { PlayOneShot(oneShot, 1f); }

        public void PlayOneShot(AudioClip oneShot, float volumeScale)
        {
            if (oneShot == null || oneShot.samples == null || oneShot.samples.Length == 0) return;
            float vol = Mathf.Clamp01(volume * volumeScale);
            if (vol <= 0.001f) return;

            byte[] wav = AudioWav.Build(oneShot.samples, oneShot.frequency, vol);
            if (wav == null) return;

            IntPtr native = Marshal.AllocHGlobal(wav.Length);
            Marshal.Copy(wav, 0, native, wav.Length);
            Thread t = new Thread(delegate()
            {
                try { AudioWav.Play(native); }
                catch { }
                finally { try { Marshal.FreeHGlobal(native); } catch { } }
            });
            t.IsBackground = true;
            t.Start();
        }

        public void Stop() { }
    }

    internal static class AudioWav
    {
        [DllImport("winmm.dll", CharSet = CharSet.Auto)]
        private static extern bool PlaySound(IntPtr data, IntPtr module, uint flags);

        private const uint SND_MEMORY = 0x0004;
        private const uint SND_NODEFAULT = 0x0002;

        internal static void Play(IntPtr data) { PlaySound(data, IntPtr.Zero, SND_MEMORY | SND_NODEFAULT); }

        internal static byte[] Build(float[] samples, int frequency, float volume)
        {
            if (samples == null || samples.Length == 0) return null;
            int count = samples.Length;
            int dataSize = count * 2;
            byte[] wav = new byte[44 + dataSize];

            WriteAscii(wav, 0, "RIFF");
            WriteInt(wav, 4, 36 + dataSize);
            WriteAscii(wav, 8, "WAVE");
            WriteAscii(wav, 12, "fmt ");
            WriteInt(wav, 16, 16);
            WriteShort(wav, 20, 1);              // PCM
            WriteShort(wav, 22, 1);              // mono
            WriteInt(wav, 24, frequency);
            WriteInt(wav, 28, frequency * 2);    // byte rate
            WriteShort(wav, 32, 2);              // block align
            WriteShort(wav, 34, 16);             // bits
            WriteAscii(wav, 36, "data");
            WriteInt(wav, 40, dataSize);

            for (int i = 0; i < count; i++)
            {
                float v = samples[i] * volume;
                if (v > 1f) v = 1f;
                if (v < -1f) v = -1f;
                short s = (short)(v * 32000f);
                wav[44 + i * 2] = (byte)(s & 0xFF);
                wav[45 + i * 2] = (byte)((s >> 8) & 0xFF);
            }
            return wav;
        }

        private static void WriteAscii(byte[] buf, int offset, string text)
        {
            for (int i = 0; i < text.Length; i++) buf[offset + i] = (byte)text[i];
        }

        private static void WriteInt(byte[] buf, int offset, int value)
        {
            buf[offset] = (byte)(value & 0xFF);
            buf[offset + 1] = (byte)((value >> 8) & 0xFF);
            buf[offset + 2] = (byte)((value >> 16) & 0xFF);
            buf[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        private static void WriteShort(byte[] buf, int offset, int value)
        {
            buf[offset] = (byte)(value & 0xFF);
            buf[offset + 1] = (byte)((value >> 8) & 0xFF);
        }
    }

    // ==================== 3D 软件渲染 ====================

    /// <summary>
    /// 透视投影的光栅化渲染：把场景里所有 MeshRenderer 的立方体 / 四边形
    /// 按深度从远到近绘制（画家算法），带近平面裁剪、背面剔除、方向光着色与距离雾。
    /// </summary>
    internal static class RuntimeRender3D
    {
        private struct Poly
        {
            public Vector3[] verts;
            public Vector3 normal;
            public Vector3 center;
            public Color color;
            public bool doubleSided;
            /// <summary>是否描边：曲面网格关闭描边，避免表面出现网格线</summary>
            public bool drawEdge;
            public float depth;
            /// <summary>地面（Plane）：先于阴影绘制，用于承接投影阴影</summary>
            public bool ground;
            /// <summary>Albedo 贴图（非空时按 UV 逐像素采样绘制）</summary>
            public System.Drawing.Bitmap texture;
            /// <summary>逐顶点 UV（与 verts 一一对应，单位为贴图像素）</summary>
            public float[] uvs;
            /// <summary>光照明暗系数（贴图绘制后用作压暗叠层）</summary>
            public float shade;
        }

        private static readonly List<Poly> Polys = new List<Poly>();

        /// <summary>计算出的平面投影阴影多边形（世界坐标，已打到 y=0 地面）</summary>
        private static readonly List<Poly> Shadows = new List<Poly>();

        private const float FogNear = 26f;
        private const float FogFar = 95f;

        /// <summary>阴影合成遮罩（复用，随视口尺寸重建）</summary>
        private static Bitmap _shadowMaskBuf;

        /// <summary>阴影不透明度：无论多少个投影面片重叠都只压暗这一次</summary>
        private const float ShadowOpacity = 0.4f;

        private static readonly Vector3[] CubeCorners =
        {
            new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, -0.5f, -0.5f),
            new Vector3(0.5f, 0.5f, -0.5f), new Vector3(-0.5f, 0.5f, -0.5f),
            new Vector3(-0.5f, -0.5f, 0.5f), new Vector3(0.5f, -0.5f, 0.5f),
            new Vector3(0.5f, 0.5f, 0.5f), new Vector3(-0.5f, 0.5f, 0.5f)
        };

        private static readonly int[][] CubeFaces =
        {
            new[] { 0, 3, 2, 1 }, // 背面 -Z
            new[] { 4, 5, 6, 7 }, // 正面 +Z
            new[] { 0, 4, 7, 3 }, // 左  -X
            new[] { 1, 2, 6, 5 }, // 右  +X
            new[] { 0, 1, 5, 4 }, // 底  -Y
            new[] { 3, 7, 6, 2 }  // 顶  +Y
        };

        private static readonly Vector3[] FaceNormals =
        {
            new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, 1f),
            new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f),
            new Vector3(0f, -1f, 0f), new Vector3(0f, 1f, 0f)
        };

        private static readonly Vector3 LightDir = new Vector3(-0.38f, -0.82f, -0.42f).normalized;

        /// <summary>近平面距离：AddPoly 的近平面剔除与 ClipNear 裁剪共用，保证两处一致。</summary>
        private const float NearPlane = 0.08f;

        // =============== 绘制对象池（消灭每帧数万次 GC 分配）================

        private static readonly Dictionary<int, SolidBrush> _brushCache = new Dictionary<int, SolidBrush>();
        private static readonly Dictionary<int, Pen> _penCache = new Dictionary<int, Pen>();

        /// <summary>从统一池里取 SolidBrush（按 ARGB 整数缓存），永不释放</summary>
        private static SolidBrush Brush(int argb)
        {
            SolidBrush b;
            if (!_brushCache.TryGetValue(argb, out b))
            {
                b = new SolidBrush(System.Drawing.Color.FromArgb(argb));
                _brushCache[argb] = b;
            }
            return b;
        }

        /// <summary>从统一池里取 Pen（按 ARGB 整数缓存，宽度 1.0），永不释放</summary>
        private static Pen Pen1(int argb)
        {
            Pen p;
            if (!_penCache.TryGetValue(argb, out p))
            {
                p = new Pen(System.Drawing.Color.FromArgb(argb), 1f);
                p.LineJoin = LineJoin.Round;
                _penCache[argb] = p;
            }
            return p;
        }

        /// <summary>画 Polygon 用的 PointF[] 可复用缓冲池，容量自动按当前需求增长</summary>
        private static PointF[] _pointBuf = new PointF[16];
        private static Vector3[] _camBuf = new Vector3[16];

        private static PointF[] EnsurePointBuf(int n)
        {
            if (_pointBuf.Length < n) _pointBuf = new PointF[Math.Max(n, _pointBuf.Length * 2)];
            return _pointBuf;
        }

        private static Vector3[] EnsureCamBuf(int n)
        {
            if (_camBuf.Length < n) _camBuf = new Vector3[Math.Max(n, _camBuf.Length * 2)];
            return _camBuf;
        }

        public static void Render(Graphics g, Rectangle view, Camera cam, Color background)
        {
            Render(g, view, cam, background, true);
        }

        /// <summary>正交投影缩放（像素/世界单位），由每帧 Render 设置；0 表示该帧使用透视投影</summary>
        private static float _orthoScale;

        /// <param name="clearBackground">为 false 时不填充天空渐变，仅把网格体叠加到已有画面上（供编辑器 Scene 视图预览用）</param>
        public static void Render(Graphics g, Rectangle view, Camera cam, Color background, bool clearBackground)
        {
            Polys.Clear();
            Shadows.Clear();
            if (cam == null || view.Width < 2 || view.Height < 2) return;

            if (clearBackground)
            {
                // 天空渐变（上亮下暗），比纯色背景更有纵深
                Color top = new Color(
                    Mathf.Clamp01(background.r * 1.45f + 0.10f),
                    Mathf.Clamp01(background.g * 1.45f + 0.10f),
                    Mathf.Clamp01(background.b * 1.45f + 0.12f), 1f);
                Color bottom = new Color(
                    Mathf.Clamp01(background.r * 0.72f),
                    Mathf.Clamp01(background.g * 0.72f),
                    Mathf.Clamp01(background.b * 0.78f), 1f);
                using (LinearGradientBrush sky = new LinearGradientBrush(
                    new RectangleF(view.X, view.Y, view.Width, view.Height),
                    ToDrawing(top), ToDrawing(bottom), LinearGradientMode.Vertical))
                    g.FillRectangle(sky, view);
            }

            Vector3 camPos = cam.transform.position;
            Quaternion camRot = cam.transform.rotation;
            Vector3 camRight = camRot * new Vector3(1f, 0f, 0f);
            Vector3 camUp = camRot * new Vector3(0f, 1f, 0f);
            Vector3 camFwd = camRot * new Vector3(0f, 0f, 1f);

            float fov = Mathf.Clamp(cam.fieldOfView, 20f, 120f);
            float focal = (view.Height * 0.5f) / Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f);
            float near = NearPlane;
            // 正交相机：世界单位按固定比例映射到像素（与 SpriteRenderer 的 PPU 一致），不做距离衰减
            _orthoScale = cam.orthographic
                ? view.Height / (2f * Mathf.Max(0.01f, cam.orthographicSize))
                : 0f;

            // 阴影投射体先登记，等确定地面高度后统一投影（Plane 可能排在物体之后）
            List<int> casterStarts = new List<int>();
            List<int> casterEnds = new List<int>();
            List<MeshRenderer> casterRenderers = new List<MeshRenderer>();
            List<Mesh.Kind> casterKinds = new List<Mesh.Kind>();

            foreach (GameObject go in RuntimeScene.GameObjects)
            {
                if (go == null || !go.activeInHierarchy) continue;
                MeshRenderer mr = null;
                MeshFilter filter = null;
                foreach (Component c in go.components)
                {
                    if (mr == null) mr = c as MeshRenderer;
                    if (filter == null) filter = c as MeshFilter;
                }
                if (mr == null || !mr.enabled) continue;

                int polyStart = Polys.Count;
                Mesh mesh = filter != null ? filter.mesh : null;
                Transform tr = go.transform;
                Vector3 scale = tr.localScale;
                Quaternion rot = mr.billboard ? Quaternion.identity : tr.rotation;

                // ========== 粗粒度视锥剔除：整个节点跳过 ==========
                // 估算节点世界包围半径（不同 Mesh kind 的包围盒近似）
                float nodeRadius;
                float sx = Math.Abs(scale.x), sy = Math.Abs(scale.y), sz = Math.Abs(scale.z);
                float maxAxis = Mathf.Max(Mathf.Max(sx, sy), sz);
                switch (mesh != null ? mesh.kind : Mesh.Kind.Cube)
                {
                    case Mesh.Kind.Quad:
                    case Mesh.Kind.Plane:
                        nodeRadius = maxAxis * 0.5f + maxAxis * 0.5f;
                        break;
                    case Mesh.Kind.Sphere:
                        nodeRadius = maxAxis * 0.5f;
                        break;
                    case Mesh.Kind.Capsule:
                    case Mesh.Kind.Cylinder:
                        nodeRadius = maxAxis * 0.5f + sy;
                        break;
                    default:
                        // Cube / Custom(归一化模型)
                        nodeRadius = maxAxis * 0.6f;
                        break;
                }
                Vector3 toNode = tr.position - camPos;
                float nodeDist = Vector3Dot(toNode, camFwd);

                // 彻底在相机后方 → 跳过整个节点（不做任何顶点变换）
                if (nodeDist < -nodeRadius * 1.2f) continue;
                // 超出远裁剪面（雾的远端）→ 也跳过
                if (nodeDist > FogFar + nodeRadius) continue;

                // 粗略横向/纵向视锥跳过（避免视野外物体做全量顶点变换）
                if (nodeDist > NearPlane)
                {
                    float rightOff = Vector3Dot(toNode, camRight);
                    float upOff = Vector3Dot(toNode, camUp);
                    if (_orthoScale > 0f)
                    {
                        // 正交投影可见范围固定：半高 = orthographicSize，半宽按视口宽高比换算
                        float halfH = cam.orthographicSize + nodeRadius;
                        float halfW = cam.orthographicSize * (view.Width / (float)view.Height) + nodeRadius;
                        if (Math.Abs(rightOff) > halfW || Math.Abs(upOff) > halfH) continue;
                    }
                    else
                    {
                        float horizLimit = nodeDist * Mathf.Tan(Mathf.Clamp(cam.fieldOfView, 20f, 120f) * Mathf.Deg2Rad * 0.5f) + nodeRadius * 0.6f;
                        float vertLimit = nodeDist * Mathf.Tan(45f * Mathf.Deg2Rad * 0.5f) + nodeRadius * 0.6f;
                        if (Math.Abs(rightOff) > horizLimit && Math.Abs(upOff) > vertLimit && nodeDist > 5f) continue;
                    }
                }

                if (mesh != null && mesh.kind == Mesh.Kind.Quad)
                {
                    Vector3 right = mr.billboard ? camRight : (rot * new Vector3(1f, 0f, 0f));
                    Vector3 up = mr.billboard ? camUp : (rot * new Vector3(0f, 1f, 0f));
                    Vector3 c = tr.position;
                    Vector3 hx = right * (Math.Abs(scale.x) * 0.5f);
                    Vector3 hy = up * (Math.Abs(scale.y) * 0.5f);
                    Vector3 normal = mr.billboard ? -camFwd : (rot * new Vector3(0f, 0f, 1f));

                    Vector3[] v =
                    {
                        c - hx - hy, c + hx - hy, c + hx + hy, c - hx + hy
                    };
                    // 1×1 平面片，双面可见（Unity Quad 为单面，这里为保证编辑/游戏中任意角度都能看到改为双面）
                    AddPoly(v, normal, c, mr, camPos, camFwd, false, true, true);
                }
                else if (mesh != null && mesh.kind == Mesh.Kind.Sphere)
                {
                    AddSphere(tr.position, rot, scale, mr, camPos, camFwd);
                }
                else if (mesh != null && mesh.kind == Mesh.Kind.Capsule)
                {
                    AddCapsule(tr.position, rot, scale, mr, camPos, camFwd);
                }
                else if (mesh != null && mesh.kind == Mesh.Kind.Cylinder)
                {
                    AddCylinder(tr.position, rot, scale, mr, camPos, camFwd);
                }
                else if (mesh != null && mesh.kind == Mesh.Kind.Plane)
                {
                    // Unity 平面：scale=1 时为 10×10，朝上（+Y），无厚度、单面可见
                    Vector3 pr = rot * new Vector3(1f, 0f, 0f);
                    Vector3 pf = rot * new Vector3(0f, 0f, 1f);
                    float hx = Math.Abs(scale.x) * 5f;
                    float hz = Math.Abs(scale.z) * 5f;
                    Vector3 c = tr.position;
                    Vector3 normal = rot * new Vector3(0f, 1f, 0f);

                    Vector3[] pv =
                    {
                        c - pr * hx - pf * hz, c + pr * hx - pf * hz,
                        c + pr * hx + pf * hz, c - pr * hx + pf * hz
                    };
                    int planeIndex = Polys.Count;
                    AddPoly(pv, normal, c, mr, camPos, camFwd, false, false);
                    if (Polys.Count > planeIndex)
                    {
                        // 朝上的平面视为地面：先画地面、再画阴影，保证阴影落在它上面
                        Poly groundPoly = Polys[planeIndex];
                        groundPoly.ground = normal.y > 0.9f;
                        Polys[planeIndex] = groundPoly;
                    }
                }
                else if (mesh != null && mesh.kind == Mesh.Kind.Custom)
                {
                    AddCustomMesh(mesh, tr.position, rot, scale, mr, camPos, camFwd);
                }
                else
                {
                    Vector3[] world = new Vector3[8];
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 local = CubeCorners[i];
                        world[i] = tr.position + rot * new Vector3(local.x * scale.x, local.y * scale.y, local.z * scale.z);
                    }

                    // 相机是否落在该立方体的定向包围盒内部：决定是否关闭背面剔除（见 AddPoly）。
                    bool inside = IsInsideBox(camPos, tr.position, rot, scale);
                    for (int f = 0; f < 6; f++)
                    {
                        int[] idx = CubeFaces[f];
                        Vector3[] v = { world[idx[0]], world[idx[1]], world[idx[2]], world[idx[3]] };
                        Vector3 normal = rot * FaceNormals[f];
                        Vector3 center = (v[0] + v[1] + v[2] + v[3]) * 0.25f;
                        AddPoly(v, normal, center, mr, camPos, camFwd, inside);
                    }
                }

                // 登记为本帧的阴影投射体（“Shadows Only” 只保留阴影、本体不显示）
                if (mesh != null && mr.castShadows != "Off")
                {
                    casterStarts.Add(polyStart);
                    casterEnds.Add(Polys.Count);
                    casterRenderers.Add(mr);
                    casterKinds.Add(mesh.kind);
                }
            }

            // 地面高度：取场景中朝上 Plane 的世界高度，阴影就投影到这个平面
            float groundY = 0f;
            foreach (Poly p in Polys)
            {
                if (!p.ground) continue;
                float sum = 0f;
                for (int i = 0; i < p.verts.Length; i++) sum += p.verts[i].y;
                groundY = sum / p.verts.Length;
                break;
            }

            for (int i = 0; i < casterStarts.Count; i++)
                CollectShadows(casterStarts[i], casterEnds[i], casterRenderers[i], casterKinds[i], groundY);

            // 从后往前移除 “Shadows Only” 物体的本体面片，避免下标错位
            for (int i = casterStarts.Count - 1; i >= 0; i--)
            {
                if (casterRenderers[i].castShadows != "Shadows Only") continue;
                Polys.RemoveRange(casterStarts[i], casterEnds[i] - casterStarts[i]);
            }

            if (Polys.Count == 0 && Shadows.Count == 0) return;

            Polys.Sort(delegate(Poly a, Poly b) { return b.depth.CompareTo(a.depth); });

            SmoothingMode oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                Color fog = new Color(background.r, background.g, background.b, 1f);

                // 1) 地面先画，阴影才能压在它上面
                foreach (Poly poly in Polys)
                    if (poly.ground)
                        DrawPoly(g, poly, view, camPos, camRight, camUp, camFwd, focal, near, fog);

                // 2) 平面投影阴影：先合成到遮罩再按固定不透明度叠加，避免重叠面片越叠越黑
                if (Shadows.Count > 0)
                    DrawShadowMask(g, view, camPos, camRight, camUp, camFwd, focal, near);

                // 3) 其余物体按画家算法绘制
                foreach (Poly poly in Polys)
                    if (!poly.ground)
                        DrawPoly(g, poly, view, camPos, camRight, camUp, camFwd, focal, near, fog);
            }
            finally
            {
                g.SmoothingMode = oldMode;
            }
        }

        /// <summary>画单个面片（含距离雾、近平面裁剪与描边）。Brush/Pen 从统一池取出，复用无 GC 分配</summary>
        private static void DrawPoly(Graphics g, Poly poly, Rectangle view, Vector3 camPos,
            Vector3 camRight, Vector3 camUp, Vector3 camFwd, float focal, float near, Color fog)
        {
            // 距离雾：远处物体逐渐融入背景色
            float fogT = Mathf.Clamp01((poly.depth - FogNear) / (FogFar - FogNear)) * 0.82f;

            // 贴图面片：逐像素 UV 采样（透视校正细分 + 仿射纹理画刷）+ 光照压暗 + 距离雾
            if (poly.texture != null && poly.uvs != null)
            {
                PointF[] texPts;
                float[] texUv;
                float[] texZ;
                if (ProjectPolyTexReuse(poly, view, camPos, camRight, camUp, camFwd, focal, near,
                        out texPts, out texUv, out texZ))
                {
                    // 贴图填充关闭抗锯齿：相邻面片共享边时不会留下发丝缝
                    System.Drawing.Drawing2D.SmoothingMode oldSmooth = g.SmoothingMode;
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                    bool filled = FillTexturedPoly(g, poly.texture, texPts, texUv, texZ);
                    g.SmoothingMode = oldSmooth;
                    if (filled)
                    {
                        float dark = Mathf.Clamp01(1f - poly.shade) * 0.85f;
                        if (dark > 0.02f)
                        {
                            using (var b = new SolidBrush(System.Drawing.Color.FromArgb((int)(dark * 255f), 0, 0, 0)))
                                g.FillPolygon(b, texPts);
                        }
                        if (fogT > 0.01f)
                        {
                            using (var b = new SolidBrush(System.Drawing.Color.FromArgb((int)(fogT * 255f), ToDrawing(fog))))
                                g.FillPolygon(b, texPts);
                        }
                        if (poly.drawEdge)
                        {
                            Color edge = new Color(poly.color.r * 0.86f, poly.color.g * 0.86f, poly.color.b * 0.86f, 1f);
                            g.DrawPolygon(Pen1(unchecked((int)ToDrawing(edge).ToArgb())), texPts);
                        }
                        return;
                    }
                }
            }

            PointF[] points = ProjectPolyReuse(poly, view, camPos, camRight, camUp, camFwd, focal, near);
            if (points == null) return;

            Color color = Color.Lerp(poly.color, fog, fogT);
            int argb = unchecked((int)ToDrawing(color).ToArgb());
            g.FillPolygon(Brush(argb), points);

            if (poly.drawEdge)
            {
                Color edge = new Color(color.r * 0.86f, color.g * 0.86f, color.b * 0.86f, color.a);
                Pen p = Pen1(unchecked((int)ToDrawing(edge).ToArgb()));
                g.DrawPolygon(p, points);
            }
            else
            {
                // 曲面网格：用同色细描边盖住相邻面之间的抗锯齿细缝，避免出现网格线
                g.DrawPolygon(Pen1(argb), points);
            }
        }

        /// <summary>世界坐标面片 → 屏幕多边形（相机空间变换 + 近平面裁剪），完全在相机后方时返回 null。
        /// 复用内部缓冲池，避免每帧 N 个面片 N 次数组分配。
        /// 防御性检查：只拦 NaN/Inf — 不拦 near 平面上的合法顶点（ClipNear 已保证所有输出顶点 z >= near）。
        /// 对投影结果再做 NaN/Inf 检查，防止 GDI+ 把正常点连到画面极远处造成尖刺/长条连线。</summary>
        private static PointF[] ProjectPolyReuse(Poly poly, Rectangle view, Vector3 camPos,
            Vector3 camRight, Vector3 camUp, Vector3 camFwd, float focal, float near)
        {
            // 相机空间坐标（x 右 / y 上 / z 前）—— 每个面 new 数组，避免 buffer pool 复用时 GDI+ 读到覆盖后的数据
            int n = poly.verts.Length;
            Vector3[] camVerts = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 d = poly.verts[i] - camPos;
                camVerts[i] = new Vector3(
                    d.x * camRight.x + d.y * camRight.y + d.z * camRight.z,
                    d.x * camUp.x + d.y * camUp.y + d.z * camUp.z,
                    d.x * camFwd.x + d.y * camFwd.y + d.z * camFwd.z);
            }

            List<Vector3> clipped = ClipNear(camVerts, near);
            if (clipped.Count < 3) return null;

            PointF[] points = new PointF[clipped.Count];
            for (int i = 0; i < clipped.Count; i++)
            {
                Vector3 c = clipped[i];

                // 投影前只拦 NaN/Inf — 不拦 z == near（ClipNear 交点顶点合法）
                if (float.IsNaN(c.x) || float.IsNaN(c.y) || float.IsNaN(c.z)
                    || float.IsInfinity(c.x) || float.IsInfinity(c.y) || float.IsInfinity(c.z))
                    return null;

                float sx, sy;
                if (_orthoScale > 0f)
                {
                    sx = view.Left + view.Width * 0.5f + c.x * _orthoScale;
                    sy = view.Top + view.Height * 0.5f - c.y * _orthoScale;
                }
                else
                {
                    sx = view.Left + view.Width * 0.5f + c.x / c.z * focal;
                    sy = view.Top + view.Height * 0.5f - c.y / c.z * focal;
                }

                // 投影结果是 NaN/Inf → 这个面有问题，整体丢弃
                if (float.IsNaN(sx) || float.IsNaN(sy) || float.IsInfinity(sx) || float.IsInfinity(sy))
                    return null;

                points[i] = new PointF(sx, sy);
            }

            return points;
        }

        /// <summary>保留旧 API，内部转调 Reuse 版本（阴影绘制仍在用）</summary>
        private static PointF[] ProjectPoly(Poly poly, Rectangle view, Vector3 camPos,
            Vector3 camRight, Vector3 camUp, Vector3 camFwd, float focal, float near)
        {
            return ProjectPolyReuse(poly, view, camPos, camRight, camUp, camFwd, focal, near);
        }

        /// <summary>带 UV 的面片投影：近平面裁剪时同步插值 UV，输出屏幕顶点与贴图坐标</summary>
        private static bool ProjectPolyTexReuse(Poly poly, Rectangle view, Vector3 camPos,
            Vector3 camRight, Vector3 camUp, Vector3 camFwd, float focal, float near,
            out PointF[] points, out float[] outUvs, out float[] outZs)
        {
            points = null;
            outUvs = null;
            outZs = null;
            int n = poly.verts.Length;
            if (n < 3 || poly.uvs == null || poly.uvs.Length < n * 2) return false;

            Vector3[] camVerts = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 d = poly.verts[i] - camPos;
                camVerts[i] = new Vector3(
                    d.x * camRight.x + d.y * camRight.y + d.z * camRight.z,
                    d.x * camUp.x + d.y * camUp.y + d.z * camUp.z,
                    d.x * camFwd.x + d.y * camFwd.y + d.z * camFwd.z);
            }

            // Sutherland-Hodgman：裁剪 z < near 的部分，交点处按比例插值 UV
            var cv = new List<Vector3>(n + 2);
            var cu = new List<float>((n + 2) * 2);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector3 a = camVerts[i], b = camVerts[j];
                float ua = poly.uvs[i * 2], va = poly.uvs[i * 2 + 1];
                float ub = poly.uvs[j * 2], vb = poly.uvs[j * 2 + 1];
                bool ain = a.z >= near, bin = b.z >= near;
                if (ain)
                {
                    cv.Add(a);
                    cu.Add(ua);
                    cu.Add(va);
                }
                if (ain != bin)
                {
                    float t = (near - a.z) / (b.z - a.z);
                    cv.Add(new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, near));
                    cu.Add(ua + (ub - ua) * t);
                    cu.Add(va + (vb - va) * t);
                }
            }
            if (cv.Count < 3) return false;

            points = new PointF[cv.Count];
            for (int i = 0; i < cv.Count; i++)
            {
                Vector3 c = cv[i];
                if (float.IsNaN(c.x) || float.IsNaN(c.y) || float.IsNaN(c.z)
                    || float.IsInfinity(c.x) || float.IsInfinity(c.y) || float.IsInfinity(c.z))
                    return false;

                float sx, sy;
                if (_orthoScale > 0f)
                {
                    sx = view.Left + view.Width * 0.5f + c.x * _orthoScale;
                    sy = view.Top + view.Height * 0.5f - c.y * _orthoScale;
                }
                else
                {
                    sx = view.Left + view.Width * 0.5f + c.x / c.z * focal;
                    sy = view.Top + view.Height * 0.5f - c.y / c.z * focal;
                }
                if (float.IsNaN(sx) || float.IsNaN(sy) || float.IsInfinity(sx) || float.IsInfinity(sy))
                    return false;
                points[i] = new PointF(sx, sy);
            }
            outUvs = cu.ToArray();
            outZs = new float[cv.Count];
            for (int i = 0; i < cv.Count; i++) outZs[i] = cv[i].z;
            return true;
        }

        /// <summary>贴图填充入口：多边形扇形拆分为三角形，按深度差自适应细分后再用仿射纹理填充。
        /// 细分时 UV 按 1/z 做透视校正插值，消除大角度斜视时的纹理拉伸。
        /// 返回 false 表示一个三角形都没画出来（退化/矩阵非法），由调用方回退为纯色填充。</summary>
        private static bool FillTexturedPoly(Graphics g, System.Drawing.Bitmap tex, PointF[] pts, float[] uv, float[] zs)
        {
            int n = pts.Length;
            if (n < 3 || uv.Length < n * 2 || zs.Length < n) return false;

            TextureBrush brush = GetTexBrush(tex);
            if (brush == null) return false;
            int drawn = 0;
            {
                for (int i = 1; i < n - 1; i++)
                {
                    PointF a = pts[0], b = pts[i], c = pts[i + 1];
                    float au = uv[0], av = uv[1];
                    float bu = uv[i * 2], bv = uv[i * 2 + 1];
                    float cu = uv[(i + 1) * 2], cv = uv[(i + 1) * 2 + 1];

                    float z0 = Math.Max(1e-4f, zs[0]);
                    float z1 = Math.Max(1e-4f, zs[i]);
                    float z2 = Math.Max(1e-4f, zs[i + 1]);
                    float maxZ = Math.Max(z0, Math.Max(z1, z2));
                    float minZ = Math.Min(z0, Math.Min(z1, z2));
                    float maxEdge = Math.Max(Dist(a, b), Math.Max(Dist(b, c), Dist(c, a)));
                    if (maxEdge < 1.5f) continue;   // 亚像素三角形，跳过不画（省 GDI+ 开销）

                    // 只有在“屏幕面积大 + 深度跨度大”时透视误差才明显，才值得细分
                    int level = 0;
                    if (maxZ > minZ * 1.15f && maxEdge > 48f) level = 1;
                    if (maxZ > minZ * 1.50f && maxEdge > 120f) level = 2;

                    int before = SubTriDrawn;
                    FillTexTriangle(g, brush, a, b, c, au, av, bu, bv, cu, cv,
                        1f / z0, 1f / z1, 1f / z2, level);
                    drawn += SubTriDrawn - before;
                }
            }
            return drawn > 0;
        }

        /// <summary>按贴图缓存画刷：GDI+ 每次 new TextureBrush 都会重新准备整张纹理（1024 贴图约 1.8ms/次），
        /// 所有面片共用一个画刷、只改 Transform，开销可降一个数量级。</summary>
        private static readonly Dictionary<System.Drawing.Bitmap, TextureBrush> TexBrushCache =
            new Dictionary<System.Drawing.Bitmap, TextureBrush>();

        private static TextureBrush GetTexBrush(System.Drawing.Bitmap tex)
        {
            if (tex == null) return null;
            TextureBrush brush;
            if (TexBrushCache.TryGetValue(tex, out brush)) return brush;
            try
            {
                brush = new TextureBrush(tex, System.Drawing.Drawing2D.WrapMode.Tile);
            }
            catch (ArgumentException)
            {
                return null;   // 位图已被释放（贴图缓存换出），回退纯色填充
            }
            if (TexBrushCache.Count >= 16)
            {
                // 贴图换得太多时整体重建，避免无限增长（画刷不持有位图所有权，Dispose 只释放画刷本身）
                foreach (TextureBrush b in TexBrushCache.Values) b.Dispose();
                TexBrushCache.Clear();
            }
            TexBrushCache[tex] = brush;
            return brush;
        }

        private static float Dist(PointF a, PointF b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static PointF Mid(PointF a, PointF b)
        {
            return new PointF((a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f);
        }

        private static readonly PointF[] TriPts = new PointF[3];
        private static readonly float[] TriUv = new float[6];
        /// <summary>本帧成功画出的子三角形数（供 FillTexturedPoly 判断是否需要回退纯色）</summary>
        private static int SubTriDrawn;

        /// <summary>递归细分三角形：屏幕中点线性插值，UV 与 1/z 透视校正插值</summary>
        private static void FillTexTriangle(Graphics g, TextureBrush brush, PointF a, PointF b, PointF c,
            float au, float av, float bu, float bv, float cu, float cv,
            float iaz, float ibz, float icz, int level)
        {
            if (level <= 0)
            {
                TriPts[0] = a; TriPts[1] = b; TriPts[2] = c;
                TriUv[0] = au; TriUv[1] = av;
                TriUv[2] = bu; TriUv[3] = bv;
                TriUv[4] = cu; TriUv[5] = cv;
                FillAffineTriangle(g, brush, TriPts, TriUv);
                return;
            }

            PointF ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
            float iabz = (iaz + ibz) * 0.5f, ibcz = (ibz + icz) * 0.5f, icaz = (icz + iaz) * 0.5f;
            float sab = iaz + ibz, sbc = ibz + icz, sca = icz + iaz;
            float abu = (au * iaz + bu * ibz) / sab, abv = (av * iaz + bv * ibz) / sab;
            float bcu = (bu * ibz + cu * icz) / sbc, bcv = (bv * ibz + cv * icz) / sbc;
            float cau = (cu * icz + au * iaz) / sca, cav = (cv * icz + av * iaz) / sca;

            FillTexTriangle(g, brush, a, ab, ca, au, av, abu, abv, cau, cav, iaz, iabz, icaz, level - 1);
            FillTexTriangle(g, brush, ab, b, bc, abu, abv, bu, bv, bcu, bcv, iabz, ibz, ibcz, level - 1);
            FillTexTriangle(g, brush, ca, bc, c, cau, cav, bcu, bcv, cu, cv, icaz, ibcz, icz, level - 1);
            FillTexTriangle(g, brush, ab, bc, ca, abu, abv, bcu, bcv, cau, cav, iabz, ibcz, icaz, level - 1);
        }

        /// <summary>单个三角形：由 3 组 (u,v) ↔ 屏幕点拟合仿射矩阵，贴图按 Tile 平铺填充。
        /// 退化（屏幕/UV 面积比非法）时直接跳过——GDI+ 会对不可逆的 TextureBrush 变换抛 ArgumentException。</summary>
        private static bool FillAffineTriangle(Graphics g, TextureBrush brush, PointF[] pts, float[] uv)
        {
            double u0 = uv[0], v0 = uv[1];
            double u1 = uv[2], v1 = uv[3];
            double u2 = uv[4], v2 = uv[5];
            double x0 = pts[0].X, y0 = pts[0].Y;
            double x1 = pts[1].X, y1 = pts[1].Y;
            double x2 = pts[2].X, y2 = pts[2].Y;

            double det = (u1 - u0) * (v2 - v0) - (u2 - u0) * (v1 - v0);
            if (Math.Abs(det) < 1e-9) return false;

            float a = (float)(((x1 - x0) * (v2 - v0) - (x2 - x0) * (v1 - v0)) / det);
            float b = (float)(((x2 - x0) * (u1 - u0) - (x1 - x0) * (u2 - u0)) / det);
            float c = (float)(((y1 - y0) * (v2 - v0) - (y2 - y0) * (v1 - v0)) / det);
            float d = (float)(((y2 - y0) * (u1 - u0) - (y1 - y0) * (u2 - u0)) / det);
            float e = (float)(x0 - a * u0 - b * v0);
            float f = (float)(y0 - c * u0 - d * v0);

            // 变换矩阵必须可逆（GDI+ 硬性要求），系数过大也会让纹理采样失控
            if (float.IsNaN(a) || float.IsNaN(b) || float.IsNaN(c) || float.IsNaN(d)
                || float.IsInfinity(a) || float.IsInfinity(b) || float.IsInfinity(c) || float.IsInfinity(d))
                return false;
            double mdet = (double)a * d - (double)b * c;
            if (double.IsNaN(mdet) || double.IsInfinity(mdet) || Math.Abs(mdet) < 1e-6) return false;
            if (Math.Abs(a) > 1e6f || Math.Abs(b) > 1e6f || Math.Abs(c) > 1e6f || Math.Abs(d) > 1e6f)
                return false;

            try
            {
                using (var m = new System.Drawing.Drawing2D.Matrix(a, c, b, d, e, f))
                    brush.Transform = m;
                g.FillPolygon(brush, pts);
            }
            catch (ArgumentException)
            {
                return false;   // 底层位图失效 / GDI+ 拒绝该变换，交给调用方纯色回退
            }
            SubTriDrawn++;
            return true;
        }

        /// <summary>把某个物体本帧可见的面片顶点沿光照方向投影到地面，取凸包作为整体阴影</summary>
        private static void CollectShadows(int start, int end, MeshRenderer mr, Mesh.Kind kind, float groundY)
        {
            // 开放面（Plane/Quad）需要按单双面规则过滤；封闭网格用整体轮廓投影才不会有缝隙
            bool openSurface = kind == Mesh.Kind.Plane || kind == Mesh.Kind.Quad;
            bool twoSided = mr.castShadows == "Two Sided";

            List<Vector3> projected = new List<Vector3>();
            for (int i = start; i < end; i++)
            {
                Poly p = Polys[i];
                if (p.ground) continue;       // 地面自身不投影
                if (openSurface && !twoSided && Vector3Dot(p.normal, -LightDir) <= 0f) continue;

                for (int k = 0; k < p.verts.Length; k++)
                {
                    Vector3 v = p.verts[k];
                    // 低于地面的顶点贴回地面，避免阴影反向投射
                    if (v.y < groundY) v = new Vector3(v.x, groundY, v.z);
                    float t = (v.y - groundY) / -LightDir.y;
                    projected.Add(new Vector3(
                        v.x + LightDir.x * t, groundY, v.z + LightDir.z * t));
                }
            }

            List<Vector3> hull = ConvexHullXZ(projected);
            if (hull.Count < 3) return;   // 投影退化成点 / 线，不产生可见阴影

            Poly s = new Poly();
            s.verts = hull.ToArray();
            Shadows.Add(s);
        }

        /// <summary>XZ 平面凸包（Andrew 单调链），用于把一堆投影点合成一个完整阴影轮廓</summary>
        private static List<Vector3> ConvexHullXZ(List<Vector3> pts)
        {
            List<Vector3> result = new List<Vector3>();
            if (pts.Count < 3) return result;

            List<Vector3> sorted = new List<Vector3>(pts);
            sorted.Sort(delegate(Vector3 a, Vector3 b)
            {
                if (a.x != b.x) return a.x.CompareTo(b.x);
                return a.z.CompareTo(b.z);
            });

            // 下凸壳
            for (int i = 0; i < sorted.Count; i++)
            {
                while (result.Count >= 2 &&
                       CrossXZ(result[result.Count - 2], result[result.Count - 1], sorted[i]) <= 0f)
                    result.RemoveAt(result.Count - 1);
                result.Add(sorted[i]);
            }
            // 上凸壳
            int lowerSize = result.Count + 1;
            for (int i = sorted.Count - 2; i >= 0; i--)
            {
                while (result.Count >= lowerSize &&
                       CrossXZ(result[result.Count - 2], result[result.Count - 1], sorted[i]) <= 0f)
                    result.RemoveAt(result.Count - 1);
                result.Add(sorted[i]);
            }
            result.RemoveAt(result.Count - 1);
            return result;
        }

        private static float CrossXZ(Vector3 o, Vector3 a, Vector3 b)
        {
            return (a.x - o.x) * (b.z - o.z) - (a.z - o.z) * (b.x - o.x);
        }

        /// <summary>把阴影多边形画到遮罩上，再整体按 ShadowOpacity 合成为半透明暗色</summary>
        private static void DrawShadowMask(Graphics g, Rectangle view, Vector3 camPos,
            Vector3 camRight, Vector3 camUp, Vector3 camFwd, float focal, float near)
        {
            int W = view.Width, H = view.Height;
            if (_shadowMaskBuf == null || _shadowMaskBuf.Width != W || _shadowMaskBuf.Height != H)
            {
                if (_shadowMaskBuf != null) _shadowMaskBuf.Dispose();
                _shadowMaskBuf = new Bitmap(W, H, PixelFormat.Format32bppArgb);
            }

            using (Graphics sg = Graphics.FromImage(_shadowMaskBuf))
            {
                sg.Clear(System.Drawing.Color.Transparent);
                sg.SmoothingMode = SmoothingMode.AntiAlias;
                sg.TranslateTransform(-view.Left, -view.Top);
                using (SolidBrush brush = new SolidBrush(System.Drawing.Color.Black))
                {
                    foreach (Poly s in Shadows)
                    {
                        PointF[] pts = ProjectPoly(s, view, camPos, camRight, camUp, camFwd, focal, near);
                        if (pts == null) continue;
                        sg.FillPolygon(brush, pts);
                    }
                }
            }

            using (var attrs = new ImageAttributes())
            {
                var cm = new ColorMatrix();
                cm.Matrix33 = ShadowOpacity;
                attrs.SetColorMatrix(cm);
                g.DrawImage(_shadowMaskBuf, view, 0, 0, W, H, GraphicsUnit.Pixel, attrs);
            }
        }

        private static void AddPoly(Vector3[] verts, Vector3 normal, Vector3 center, MeshRenderer mr, Vector3 camPos, Vector3 camFwd, bool camInside, bool drawEdge = true, bool bothSides = false)
        {
            AddPoly(verts, normal, center, mr, camPos, camFwd, camInside, drawEdge, bothSides, false, Color.white, Color.black);
        }

        /// <summary>
        /// 画一个面片。overrideColor=true 时用导入模型自带的材质颜色（含透明度 / 自发光）替代节点材质，
        /// 用于 FBX 里一个网格带多个材质的情况。
        /// </summary>
        private static void AddPoly(Vector3[] verts, Vector3 normal, Vector3 center, MeshRenderer mr, Vector3 camPos, Vector3 camFwd, bool camInside, bool drawEdge, bool bothSides, bool overrideColor, Color color, Color emissive)
        {
            Vector3 toCam = camPos - center;
            // 背面剔除：仅保留下法线朝向相机的面。
            // CubeFaces 的顶点绕序与 FaceNormals 已统一为“外法线”，绕序方向与剔除判断一致。
            // 当相机位于立方体的定向包围盒内部时（室内 / 贴近并穿入墙面），朝内的面同样可见，
            // 此时跳过背面剔除，改由画家算法的深度排序处理遮挡，避免整面被裁掉导致“穿模 / 空房间”。
            if (!mr.doubleSided && !bothSides && !camInside && Vector3Dot(normal, toCam) <= 0f) return;

            // 近平面剔除：只有当面的“所有顶点”都落在近平面之后时才整体丢弃；
            // 跨近平面的面交给后面的 Sutherland-Hodgman 裁剪（ClipNear）切出可见部分。
            // 旧逻辑用“面中心深度 <= 0.05”直接 return，相机贴近/穿插立方体时会把整面、
            // 甚至整个立方体错误裁掉（表现为“看起来只有一个面 / 立方体消失”）。
            bool anyInFront = false;
            float minDepth = float.MaxValue;
            for (int i = 0; i < verts.Length; i++)
            {
                float z = Vector3Dot(verts[i] - camPos, camFwd);
                if (z >= NearPlane) anyInFront = true;
                if (z < minDepth) minDepth = z;
            }
            if (!anyInFront) return;

            // 排序深度：优先用面中心沿视线的距离；中心落在相机之后（贴近/穿插）时，
            // 退化为最近顶点深度，保证跨近平面的面仍按“近的后画”参与画家算法排序。
            float depth = Vector3Dot(center - camPos, camFwd);
            if (depth < NearPlane) depth = minDepth;
            if (depth < NearPlane) depth = NearPlane;

            float ndl = mr.unlit ? 1f : Mathf.Max(0f, Vector3Dot(normal, -LightDir));
            // 双面片（Quad）从背面看时按翻转后的法线取光，避免背面完全变黑
            if (!mr.unlit && bothSides && Vector3Dot(normal, toCam) < 0f)
                ndl = Mathf.Max(0f, Vector3Dot(-normal, -LightDir));
            float shade = mr.unlit ? 1f : (0.40f + 0.60f * ndl);

            // 材质参数：金属度 / 光滑度 → 高光（Blinn-Phong），金属削弱漫反射
            float metallic = Mathf.Clamp01(mr.metallic);
            float specular = 0f;
            if (!mr.unlit && ndl > 0f && metallic > 0f)
            {
                Vector3 viewDir = toCam.normalized;
                Vector3 halfDir = (viewDir - LightDir).normalized;
                float nDotH = Mathf.Max(0f, Vector3Dot(normal, halfDir));
                float power = 6f + 120f * Mathf.Clamp01(mr.smoothness);
                specular = (float)Math.Pow(nDotH, power) * metallic;
                shade *= 1f - 0.35f * metallic;
            }

            // 渲染模式：Cutout 按 Albedo 透明度裁剪，Fade / Transparent 使用半透明
            // 导入模型自带材质（overrideColor）按 Fade 语义处理，透明度直接来自 FBX 的 Opacity
            Color baseColor = overrideColor ? color : mr.color;
            // 有 Albedo 贴图时走逐像素 UV 采样：面片保留贴图引用与逐顶点 UV，
            // 由 DrawPoly 用仿射纹理画刷填充（无 UV 数据的网格按面法线做三平面投影得到 UV）
            System.Drawing.Bitmap tex = (!overrideColor && mr.texture != null) ? mr.texture : null;
            float alpha = Mathf.Clamp01(baseColor.a);
            if (overrideColor)
            {
                if (alpha < 0.02f) return;
            }
            else if (mr.renderingMode == "Cutout")
            {
                if (alpha < 0.5f) return;
                alpha = 1f;
            }
            else if (mr.renderingMode == "Opaque" || string.IsNullOrEmpty(mr.renderingMode))
            {
                alpha = 1f;
            }

            float er, eg, eb;
            if (overrideColor)
            {
                er = emissive.r;
                eg = emissive.g;
                eb = emissive.b;
            }
            else
            {
                er = mr.emission ? mr.emissionColor.r : 0f;
                eg = mr.emission ? mr.emissionColor.g : 0f;
                eb = mr.emission ? mr.emissionColor.b : 0f;
            }

            Color c = new Color(
                Mathf.Clamp01(baseColor.r * shade + specular + er),
                Mathf.Clamp01(baseColor.g * shade + specular + eg),
                Mathf.Clamp01(baseColor.b * shade + specular + eb),
                alpha);

            Poly p = new Poly();
            p.verts = verts;
            p.normal = normal;
            p.center = center;
            p.color = c;
            p.doubleSided = mr.doubleSided;
            p.drawEdge = drawEdge;
            p.depth = depth;
            p.shade = shade;
            if (tex != null)
            {
                p.texture = tex;
                p.uvs = BuildTriplanarUVs(verts, normal, Mathf.Max(0.01f, mr.textureTiling), tex.Width, tex.Height);
            }
            Polys.Add(p);
        }

        /// <summary>按面法线选择投影平面，为面片每个顶点生成贴图 UV（像素单位）</summary>
        private static float[] BuildTriplanarUVs(Vector3[] verts, Vector3 n, float tiling, int w, int h)
        {
            float ax = Math.Abs(n.x), ay = Math.Abs(n.y), az = Math.Abs(n.z);
            int mode = (ax >= ay && ax >= az) ? 0 : (ay >= az ? 1 : 2);
            float[] uvs = new float[verts.Length * 2];
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 p = verts[i];
                float u, v;
                if (mode == 0) { u = p.z; v = p.y; }
                else if (mode == 1) { u = p.x; v = p.z; }
                else { u = p.x; v = p.y; }
                uvs[i * 2] = u * tiling * w;
                uvs[i * 2 + 1] = v * tiling * h;
            }
            return uvs;
        }

        // 球体 / 胶囊体细分段数（与立方体一样的逐面平面着色，段数越多越圆滑）
        private const int SphereSegments = 40;
        private const int SphereRings = 20;
        private const int CapsuleSegments = 40;
        private const int CapsuleHalfRings = 10;

        /// <summary>
        /// 球体：经纬四边形网格，法线取球面方向，每个面片做与立方体一致的平面着色。
        /// 面片轻微外扩遮盖抗锯齿接缝，曲面不描边。
        /// </summary>
        private static void AddSphere(Vector3 pos, Quaternion rot, Vector3 scale, MeshRenderer mr, Vector3 camPos, Vector3 camFwd)
        {
            float rx = Math.Abs(scale.x) * 0.5f;
            float ry = Math.Abs(scale.y) * 0.5f;
            float rz = Math.Abs(scale.z) * 0.5f;

            for (int i = 0; i < SphereRings; i++)
            {
                float p0 = -Mathf.PI * 0.5f + Mathf.PI * i / SphereRings;
                float p1 = -Mathf.PI * 0.5f + Mathf.PI * (i + 1) / SphereRings;
                float c0 = Mathf.Cos(p0), s0 = Mathf.Sin(p0);
                float c1 = Mathf.Cos(p1), s1 = Mathf.Sin(p1);

                for (int j = 0; j < SphereSegments; j++)
                {
                    float t0 = Mathf.PI * 2f * j / SphereSegments;
                    float t1 = Mathf.PI * 2f * (j + 1) / SphereSegments;
                    float ca = Mathf.Cos(t0), sa = Mathf.Sin(t0);
                    float cb = Mathf.Cos(t1), sb = Mathf.Sin(t1);

                    Vector3[] v =
                    {
                        pos + rot * new Vector3(c0 * ca * rx, s0 * ry, c0 * sa * rz),
                        pos + rot * new Vector3(c0 * cb * rx, s0 * ry, c0 * sb * rz),
                        pos + rot * new Vector3(c1 * cb * rx, s1 * ry, c1 * sb * rz),
                        pos + rot * new Vector3(c1 * ca * rx, s1 * ry, c1 * sa * rz)
                    };
                    Vector3 center = (v[0] + v[1] + v[2] + v[3]) * 0.25f;

                    Vector3 normal = (rot * new Vector3(
                        (c0 * ca + c0 * cb + c1 * cb + c1 * ca) * 0.25f,
                        (s0 + s1) * 0.5f,
                        (c0 * sa + c0 * sb + c1 * sb + c1 * sa) * 0.25f)).normalized;

                    AddPoly(v, normal, center, mr, camPos, camFwd, false, false);
                }
            }
        }

        /// <summary>
        /// 胶囊体：上下半球 + 中间圆柱面的经纬四边形网格，逐面平面着色（与立方体一致）。
        /// Unity 尺寸：scale=1 时高 2、半径 0.5，圆柱段半长 = scale.y - 半径。
        /// </summary>
        private static void AddCapsule(Vector3 pos, Quaternion rot, Vector3 scale, MeshRenderer mr, Vector3 camPos, Vector3 camFwd)
        {
            float r = 0.5f * Mathf.Max(Math.Abs(scale.x), Math.Abs(scale.z));
            float half = Math.Abs(scale.y) - r;
            if (half < 0f) half = 0f;

            // 按纬度列出各圈：y 偏移、水平半径、法线水平因子 / 竖直分量
            int ringCount = CapsuleHalfRings * 2 + 2;
            float[] ringY = new float[ringCount];
            float[] ringR = new float[ringCount];
            float[] ringNxy = new float[ringCount];
            float[] ringNy = new float[ringCount];

            int idx = 0;
            for (int k = 0; k <= CapsuleHalfRings; k++)
            {
                float phi = -Mathf.PI * 0.5f + Mathf.PI * 0.5f * k / CapsuleHalfRings;
                float cp = Mathf.Cos(phi), sp = Mathf.Sin(phi);
                ringY[idx] = -half + r * sp;
                ringR[idx] = r * cp;
                ringNxy[idx] = cp;
                ringNy[idx] = sp;
                idx++;
            }
            // 圆柱段顶端
            ringY[idx] = half;
            ringR[idx] = r;
            ringNxy[idx] = 1f;
            ringNy[idx] = 0f;
            idx++;
            for (int k = 1; k <= CapsuleHalfRings; k++)
            {
                float phi = Mathf.PI * 0.5f * k / CapsuleHalfRings;
                float cp = Mathf.Cos(phi), sp = Mathf.Sin(phi);
                ringY[idx] = half + r * sp;
                ringR[idx] = r * cp;
                ringNxy[idx] = cp;
                ringNy[idx] = sp;
                idx++;
            }

            for (int i = 0; i < idx - 1; i++)
            {
                for (int j = 0; j < CapsuleSegments; j++)
                {
                    float t0 = Mathf.PI * 2f * j / CapsuleSegments;
                    float t1 = Mathf.PI * 2f * (j + 1) / CapsuleSegments;
                    float ca = Mathf.Cos(t0), sa = Mathf.Sin(t0);
                    float cb = Mathf.Cos(t1), sb = Mathf.Sin(t1);

                    Vector3[] v =
                    {
                        pos + rot * new Vector3(ca * ringR[i], ringY[i], sa * ringR[i]),
                        pos + rot * new Vector3(cb * ringR[i], ringY[i], sb * ringR[i]),
                        pos + rot * new Vector3(cb * ringR[i + 1], ringY[i + 1], sb * ringR[i + 1]),
                        pos + rot * new Vector3(ca * ringR[i + 1], ringY[i + 1], sa * ringR[i + 1])
                    };
                    Vector3 center = (v[0] + v[1] + v[2] + v[3]) * 0.25f;

                    Vector3 normal = (rot * new Vector3(
                        (ringNxy[i] * ca + ringNxy[i] * cb + ringNxy[i + 1] * cb + ringNxy[i + 1] * ca) * 0.25f,
                        (ringNy[i] + ringNy[i + 1]) * 0.5f,
                        (ringNxy[i] * sa + ringNxy[i] * sb + ringNxy[i + 1] * sb + ringNxy[i + 1] * sa) * 0.25f)).normalized;

                    AddPoly(v, normal, center, mr, camPos, camFwd, false, false);
                }
            }
        }

        // 圆柱细分：侧壁四边形段数（越多越圆滑）
        private const int CylinderSegments = 32;

        /// <summary>
        /// 圆柱体：32 段侧壁四边形（法线沿径向，逐面着色呈现横向明暗过渡）+ 上下两个整圆盖。
        /// 侧壁面片轻微外扩以遮盖抗锯齿接缝。
        /// </summary>
        private static void AddCylinder(Vector3 pos, Quaternion rot, Vector3 scale, MeshRenderer mr, Vector3 camPos, Vector3 camFwd)
        {
            // Unity 圆柱：scale=1 时高 2、直径 1
            float r = 0.5f * Mathf.Max(Math.Abs(scale.x), Math.Abs(scale.z));
            float halfH = Math.Abs(scale.y);
            Vector3 axis = rot * new Vector3(0f, 1f, 0f);
            Vector3 topC = pos + axis * halfH;
            Vector3 botC = pos - axis * halfH;

            Vector3[] ringTop = new Vector3[CylinderSegments];
            Vector3[] ringBot = new Vector3[CylinderSegments];
            for (int j = 0; j < CylinderSegments; j++)
            {
                float th = Mathf.PI * 2f * j / CylinderSegments;
                Vector3 d = rot * new Vector3(Mathf.Cos(th) * r, 0f, Mathf.Sin(th) * r);
                ringTop[j] = topC + d;
                ringBot[j] = botC + d;
            }

            for (int j = 0; j < CylinderSegments; j++)
            {
                int k = (j + 1) % CylinderSegments;
                Vector3[] v = { ringBot[j], ringBot[k], ringTop[k], ringTop[j] };
                Vector3 center = (v[0] + v[1] + v[2] + v[3]) * 0.25f;

                float mid = Mathf.PI * 2f * (j + 0.5f) / CylinderSegments;
                Vector3 normal = (rot * new Vector3(Mathf.Cos(mid), 0f, Mathf.Sin(mid))).normalized;

                // 接缝由绘制阶段的同色描边处理，这里保持精确几何，避免面片相互覆盖产生斑点
                AddPoly(v, normal, center, mr, camPos, camFwd, false, false);
            }

            // 上下盖：整圆作为凸多边形一次填充
            AddPoly(ringTop, axis, topC, mr, camPos, camFwd, false, false);
            AddPoly(ringBot, new Vector3(-axis.x, -axis.y, -axis.z), botC, mr, camPos, camFwd, false, false);
        }

        /// <summary>
        /// 自定义三角网格（导入的 FBX）：逐三角面做变换、背面剔除与平面/顶点法线着色。
        /// 顶点已在导入阶段归一化（最大边长 1、底部贴 y=0），这里只负责 Transform 与绘制。
        /// </summary>
        private static void AddCustomMesh(Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale,
            MeshRenderer mr, Vector3 camPos, Vector3 camFwd)
        {
            float[] v = mesh.vertices;
            int[] tris = mesh.triangles;
            if (v == null || tris == null) return;

            int vertexCount = v.Length / 3;
            bool hasNormals = mesh.normals != null && mesh.normals.Length >= vertexCount * 3;
            bool useImported = mr.useImportedMaterials && mesh.hasImportedMaterials;
            int[] triMats = useImported ? mesh.triangleMaterials : null;

            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int ia = tris[i], ib = tris[i + 1], ic = tris[i + 2];
                if (ia < 0 || ib < 0 || ic < 0 || ia >= vertexCount || ib >= vertexCount || ic >= vertexCount)
                    continue;

                Vector3 a = TransformPoint(v, ia, pos, rot, scale);
                Vector3 b = TransformPoint(v, ib, pos, rot, scale);
                Vector3 c = TransformPoint(v, ic, pos, rot, scale);

                Vector3 normal;
                Vector3 edge1 = b - a;
                Vector3 edge2 = c - a;
                normal = new Vector3(
                    edge1.y * edge2.z - edge1.z * edge2.y,
                    edge1.z * edge2.x - edge1.x * edge2.z,
                    edge1.x * edge2.y - edge1.y * edge2.x);
                float len = normal.magnitude;
                if (len < 1e-9f) continue;       // 退化三角面
                normal = normal * (1f / len);

                if (hasNormals)
                {
                    // 顶点法线平均后旋转到世界空间；若与绕序相反则以绕序为准，避免内翻
                    float nx = (mesh.normals[ia * 3] + mesh.normals[ib * 3] + mesh.normals[ic * 3]) / 3f;
                    float ny = (mesh.normals[ia * 3 + 1] + mesh.normals[ib * 3 + 1] + mesh.normals[ic * 3 + 1]) / 3f;
                    float nz = (mesh.normals[ia * 3 + 2] + mesh.normals[ib * 3 + 2] + mesh.normals[ic * 3 + 2]) / 3f;
                    Vector3 smooth = rot * new Vector3(nx, ny, nz);
                    float mag = smooth.magnitude;
                    if (mag > 1e-6f)
                    {
                        smooth = smooth * (1f / mag);
                        if (smooth.x * normal.x + smooth.y * normal.y + smooth.z * normal.z < 0f)
                            smooth = new Vector3(-smooth.x, -smooth.y, -smooth.z);
                        normal = smooth;
                    }
                }

                Vector3 center = new Vector3(
                    (a.x + b.x + c.x) / 3f,
                    (a.y + b.y + c.y) / 3f,
                    (a.z + b.z + c.z) / 3f);

                bool hasColor = false;
                Color matColor = Color.white;
                Color matEmissive = Color.black;
                if (triMats != null)
                {
                    int triIndex = i / 3;
                    int mi = triIndex < triMats.Length ? triMats[triIndex] : -1;
                    if (mi >= 0 && mesh.materialColors != null && mi < mesh.materialColors.Length)
                    {
                        hasColor = true;
                        matColor = mesh.materialColors[mi];
                        if (mesh.materialEmissive != null && mi < mesh.materialEmissive.Length)
                            matEmissive = mesh.materialEmissive[mi];
                    }
                }

                AddPoly(new[] { a, b, c }, normal, center, mr, camPos, camFwd, false, false, false,
                    hasColor, matColor, matEmissive);
            }
        }

        private static Vector3 TransformPoint(float[] v, int index, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            Vector3 local = new Vector3(v[index * 3] * scale.x, v[index * 3 + 1] * scale.y, v[index * 3 + 2] * scale.z);
            return pos + rot * local;
        }

        private static List<Vector3> ClipNear(Vector3[] verts, float near)
        {
            List<Vector3> output = new List<Vector3>(8);
            int n = verts.Length;
            const float kDzEpsilon = 1e-5f;  // 相邻顶点 z 差小于此值视为退化边（跳过插值交点）
            for (int i = 0; i < n; i++)
            {
                Vector3 current = verts[i];
                Vector3 next = verts[(i + 1) % n];
                bool currentIn = current.z >= near;
                bool nextIn = next.z >= near;

                if (currentIn) output.Add(current);
                if (currentIn != nextIn)
                {
                    float dz = next.z - current.z;
                    // 除零防护：几乎平行于近平面的边（dz ≈ 0）跳过这条插值。
                    // 物理上 currentIn != nextIn 意味着一个顶点在 near 的一侧、一个在另一侧，
                    // dz ≈ 0 是浮点精度爆炸出来的退化情况，跳过交点即可。
                    if (Math.Abs(dz) < kDzEpsilon) continue;

                    float t = (near - current.z) / dz;
                    float ix = current.x + (next.x - current.x) * t;
                    float iy = current.y + (next.y - current.y) * t;

                    // 二次保险：插值点不能包含 NaN/Inf
                    if (float.IsNaN(ix) || float.IsInfinity(ix)
                        || float.IsNaN(iy) || float.IsInfinity(iy)) continue;

                    output.Add(new Vector3(ix, iy, near));
                }
            }
            return output;
        }

        private static float Vector3Dot(Vector3 a, Vector3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }

        /// <summary>判断相机是否位于立方体的定向包围盒（OBB）内部。</summary>
        private static bool IsInsideBox(Vector3 camPos, Vector3 boxPos, Quaternion boxRot, Vector3 scale)
        {
            Vector3 d = camPos - boxPos;
            // 旋转矩阵正交，逆变换等于用局部基向量做点积（把相机坐标变换到盒子的局部空间）
            Vector3 ex = boxRot * new Vector3(1f, 0f, 0f);
            Vector3 ey = boxRot * new Vector3(0f, 1f, 0f);
            Vector3 ez = boxRot * new Vector3(0f, 0f, 1f);
            float lx = Vector3Dot(d, ex);
            float ly = Vector3Dot(d, ey);
            float lz = Vector3Dot(d, ez);
            float hx = Math.Abs(scale.x) * 0.5f;
            float hy = Math.Abs(scale.y) * 0.5f;
            float hz = Math.Abs(scale.z) * 0.5f;
            return lx >= -hx && lx <= hx
                && ly >= -hy && ly <= hy
                && lz >= -hz && lz <= hz;
        }

        private static System.Drawing.Color ToDrawing(UnityEngine.Color c)
        {
            return System.Drawing.Color.FromArgb(
                (int)(Mathf.Clamp01(c.a) * 255f),
                (int)(Mathf.Clamp01(c.r) * 255f),
                (int)(Mathf.Clamp01(c.g) * 255f),
                (int)(Mathf.Clamp01(c.b) * 255f));
        }
    }
}
