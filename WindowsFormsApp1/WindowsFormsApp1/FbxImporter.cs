using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace WindowsFormsApp1
{
    /// <summary>
    /// 纯 C# 的 FBX 网格导入器（不依赖 Autodesk SDK / Assimp）。
    /// 支持二进制 FBX（含 zlib 压缩属性数组）与 ASCII FBX，读取
    /// Vertices / PolygonVertexIndex / LayerElementNormal / Material / AnimationCurveNode，
    /// 然后做轴向转换（Z-up → Y-up）、包围盒居中与统一缩放归一化。
    /// 材质只取纯色（Diffuse / Opacity / Emissive）不加载贴图。
    /// 动画支持对象级 Transform 关键帧；另外对旧版（FBX 6.x，网格内嵌在 Model 里、动画放在 Takes 里）
    /// 的骨骼蒙皮文件支持逐骨骼 CPU 蒙皮（Deformer / Cluster / Pose + Take 通道）。
    /// 遇到损坏或不支持的格式时返回清晰错误信息而不抛异常。
    /// </summary>
    internal static class FbxImporter
    {
        internal sealed class ImportResult
        {
            /// <summary>归一化后的顶点（每 3 个 float 一个点，底部贴 y=0，最大尺寸 1）</summary>
            public float[] Vertices;
            public int[] Triangles;
            /// <summary>与 Vertices 对齐的顶点法线，可能为 null</summary>
            public float[] Normals;
            /// <summary>每个三角面使用的材质下标（对应 Materials，-1 表示未指定材质）</summary>
            public int[] TriangleMaterials;
            /// <summary>从 FBX 里解析出的材质（纯色 + 透明度 + 自发光，不含贴图）</summary>
            public MaterialInfo[] Materials;
            /// <summary>顶点归一化时使用的缩放系数（动画位移需要按同一系数换算）</summary>
            public float UnitScale = 1f;
            /// <summary>对象级关键帧动画（Transform 平移 / 旋转 / 缩放，不含骨骼蒙皮）</summary>
            public AnimationClipInfo[] Animations;
            /// <summary>模型是否含骨骼蒙皮（Deformer::Skin），这类文件的曲线是骨骼局部姿态，不适合自动当作物体的动画播放</summary>
            public bool HasSkinning;
            /// <summary>骨骼蒙皮数据（旧版 FBX 6.x 支持）；为 null 表示没有可用的蒙皮</summary>
            public SkinInfo Skin;
            /// <summary>逐骨骼蒙皮动画剪辑（旧版 Takes 通道）；为 null 表示没有</summary>
            public SkeletalClipInfo[] SkeletalAnimations;
            /// <summary>未归一化的网格顶点（已做 Z-up → Y-up，蒙皮计算使用）</summary>
            public float[] RawVertices;
            /// <summary>网格来源（几何体 id / 顶点起始下标 / 顶点数），蒙皮权重要按它换算全局顶点号</summary>
            internal List<GeoEntry> GeoEntries;
            public string Error;

            public bool Ok { get { return Vertices != null && Triangles != null && Triangles.Length >= 3; } }

            /// <summary>骨骼蒙皮剪辑名（顺序与 SkeletalAnimations 一致）</summary>
            public string[] SkeletalClipNames
            {
                get
                {
                    if (SkeletalAnimations == null || SkeletalAnimations.Length == 0) return null;
                    var names = new string[SkeletalAnimations.Length];
                    for (int i = 0; i < names.Length; i++) names[i] = SkeletalAnimations[i].Name;
                    return names;
                }
            }

            public SkeletalClipInfo FindSkeletalClip(string name)
            {
                if (SkeletalAnimations == null) return null;
                foreach (SkeletalClipInfo c in SkeletalAnimations)
                    if (string.Equals(c.Name, name, StringComparison.Ordinal)) return c;
                return null;
            }
        }

        /// <summary>网格来源：一个几何体在合并后的顶点数组里占用的区间</summary>
        internal sealed class GeoEntry
        {
            public long Id;
            public int BaseIndex;
            public int VertexCount;
            /// <summary>旧版 FBX 的网格直接内嵌在 Model 节点里（没有独立 Geometry 对象）</summary>
            public bool Legacy;
        }

        /// <summary>
        /// 骨骼蒙皮：骨骼名 / 父骨骼 / 静止姿态局部变换 / 绑定姿态逆矩阵，
        /// 以及逐顶点最多 4 个骨骼权重。顶点保存在原始 FBX 空间（Y-up 转换后、归一化前）。
        /// </summary>
        internal sealed class SkinInfo
        {
            public string[] BoneNames;
            public int[] BoneParents;
            public float[] RestT;
            public float[] RestR;
            public float[] RestS;
            public float[] PreRotation;
            public int[] RotationOrder;
            /// <summary>每根骨骼 16 个 float 的绑定姿态逆矩阵（行主序、列向量约定）</summary>
            public float[] InverseBind;
            /// <summary>每顶点 4 个骨骼下标，-1 表示空槽</summary>
            public int[] VertexBones;
            /// <summary>每顶点 4 个权重，已归一化</summary>
            public float[] VertexWeights;
            public float[] RestVertices;
            public int UpAxis = 1;
            public float NormalizeScale = 1f;
            public float OffsetX, OffsetY, OffsetZ;

            public int BoneCount { get { return BoneNames == null ? 0 : BoneNames.Length; } }
            public int VertexCount { get { return RestVertices == null ? 0 : RestVertices.Length / 3; } }
        }

        /// <summary>一根骨骼的动画轨道（空曲线表示沿用静止姿态）</summary>
        internal sealed class BoneTrackInfo
        {
            public AnimationCurveInfo TX, TY, TZ;
            public AnimationCurveInfo RX, RY, RZ;
            public AnimationCurveInfo SX, SY, SZ;

            public bool HasAny
            {
                get
                {
                    return TX != null || TY != null || TZ != null
                        || RX != null || RY != null || RZ != null
                        || SX != null || SY != null || SZ != null;
                }
            }
        }

        /// <summary>逐骨骼蒙皮的动画剪辑（骨骼局部 T/R/S 曲线，角度为角度制）</summary>
        internal sealed class SkeletalClipInfo
        {
            public string Name = "Take 001";
            public float Length = 1f;
            public BoneTrackInfo[] Bones;
        }

        /// <summary>FBX 材质：Diffuse 颜色 / 不透明度 / 自发光（贴图不参与软件渲染）</summary>
        internal sealed class MaterialInfo
        {
            public string Name = "";
            public float R = 1f, G = 1f, B = 1f, A = 1f;
            public float EmissiveR, EmissiveG, EmissiveB;
        }

        /// <summary>单条浮点曲线（KeyTime 已换算成秒，线性插值采样）</summary>
        internal sealed class AnimationCurveInfo
        {
            public float[] Times;
            public float[] Values;
            public float Default;

            public float Evaluate(float t)
            {
                if (Times == null || Times.Length == 0) return Default;
                if (t <= Times[0]) return Values[0];
                int last = Times.Length - 1;
                if (t >= Times[last]) return Values[last];
                int lo = 0, hi = last;
                while (hi - lo > 1)
                {
                    int mid = (lo + hi) >> 1;
                    if (Times[mid] <= t) lo = mid; else hi = mid;
                }
                float span = Times[hi] - Times[lo];
                if (span <= 1e-9f) return Values[hi];
                return Values[lo] + (Values[hi] - Values[lo]) * ((t - Times[lo]) / span);
            }
        }

        /// <summary>一条 Transform 轨道（T=平移 / R=旋转 / S=缩放），各含 X/Y/Z 三条曲线</summary>
        internal sealed class AnimationTrackInfo
        {
            public string Property = "";
            public AnimationCurveInfo X, Y, Z;

            public float ValueX(float t) { return X != null ? X.Evaluate(t) : 0f; }
            public float ValueY(float t) { return Y != null ? Y.Evaluate(t) : 0f; }
            public float ValueZ(float t) { return Z != null ? Z.Evaluate(t) : 0f; }
        }

        /// <summary>一个对象级动画剪辑（同名 Take），长度单位为秒</summary>
        internal sealed class AnimationClipInfo
        {
            public string Name = "Take 001";
            public float Length = 1f;
            public AnimationTrackInfo[] Tracks;
        }

        private sealed class FbxNodeModel
        {
            public string Name = "";
            public readonly List<object> Props = new List<object>();
            public readonly List<FbxNodeModel> Children = new List<FbxNodeModel>();
        }

        // ==================== 对外入口 ====================

        public static ImportResult Load(string absPath)
        {
            var result = new ImportResult();
            byte[] data;
            try
            {
                data = File.ReadAllBytes(absPath);
            }
            catch (Exception ex)
            {
                result.Error = "无法读取文件：" + ex.Message;
                return result;
            }
            if (data.Length < 16)
            {
                result.Error = "文件为空或过小，不是有效的 FBX。";
                return result;
            }

            FbxNodeModel root;
            try
            {
                if (IsBinaryFbx(data)) root = ParseBinary(data);
                else root = ParseAscii(data);
            }
            catch (Exception ex)
            {
                result.Error = "FBX 解析失败（文件损坏或格式不受支持）：" + ex.Message;
                return result;
            }

            if (root == null)
            {
                result.Error = "无法识别该文件：既不是二进制 FBX，也不是 ASCII FBX。";
                return result;
            }

            try
            {
                BuildMesh(root, result);
                if (result.Ok)
                {
                    // Deformer / SubDeformer 存在即说明是蒙皮绑定（骨骼局部姿态不能当物体动画播）
                    result.HasSkinning = CollectObjects(root, "Deformer").Count > 0;
                    if (result.HasSkinning)
                    {
                        try { BuildSkin(root, result); }
                        catch { result.Skin = null; }          // 蒙皮解析失败不影响静态网格
                    }
                    try { BuildAnimations(root, result); }
                    catch { result.Animations = null; }        // 动画解析失败不影响网格可用
                    if (result.Skin != null)
                    {
                        try { BuildSkeletalAnimations(root, result); }
                        catch { result.SkeletalAnimations = null; }
                    }
                }
            }
            catch (Exception ex)
            {
                result.Error = "FBX 网格转换失败：" + ex.Message;
                return result;
            }
            return result;
        }

        private static bool IsBinaryFbx(byte[] data)
        {
            if (data.Length < 23) return false;
            return Encoding.ASCII.GetString(data, 0, 18) == "Kaydara FBX Binary";
        }

        // ==================== 网格提取 / 归一化 ====================

        private static void BuildMesh(FbxNodeModel root, ImportResult result)
        {
            int upAxis = ReadUpAxis(root);
            var geometries = new List<FbxNodeModel>();
            var legacyGeo = new HashSet<FbxNodeModel>();
            CollectNodes(root, "Geometry", geometries);
            if (geometries.Count == 0)
            {
                // 旧版 FBX 6.x：网格数据（Vertices / PolygonVertexIndex / LayerElement*）直接内嵌在 Model 节点里
                foreach (FbxNodeModel m in CollectObjects(root, "Model"))
                {
                    if (FindChild(m, "Vertices") == null) continue;
                    geometries.Add(m);
                    legacyGeo.Add(m);
                }
            }
            if (geometries.Count == 0)
            {
                result.Error = "FBX 中没有找到 Geometry 节点（可能是纯动画 / 空场景文件）。";
                return;
            }

            // 材质与连接关系（材质 → 模型 / 几何体）
            var materials = new List<FbxNodeModel>();
            CollectNodes(root, "Material", materials);
            var matInfos = new List<MaterialInfo>();
            var matIds = new List<long>();
            foreach (FbxNodeModel mat in materials)
            {
                matIds.Add(ObjectId(mat));
                matInfos.Add(ParseMaterial(mat));
            }
            var connections = ReadConnections(root);
            var modelIds = new HashSet<long>();
            foreach (FbxNodeModel m in CollectObjects(root, "Model")) modelIds.Add(ObjectId(m));

            var verts = new List<float>();
            var tris = new List<int>();
            var norms = new List<float>();
            var triMats = new List<int>();
            var geoEntries = new List<GeoEntry>();
            bool anyNormal = false;
            bool missingNormal = false;

            foreach (FbxNodeModel geo in geometries)
            {
                double[] v = ReadArray(FindChild(geo, "Vertices"));
                double[] poly = ReadArray(FindChild(geo, "PolygonVertexIndex"));
                if (v == null || poly == null || v.Length < 9 || poly.Length < 3) continue;

                int baseIndex = verts.Count / 3;
                int localCount = v.Length / 3;
                for (int i = 0; i + 2 < v.Length; i += 3)
                {
                    float x = (float)v[i], y = (float)v[i + 1], z = (float)v[i + 2];
                    if (upAxis == 2)
                    {
                        // Z-up（3ds Max / Maya 常见）→ Y-up
                        float ny = z, nz = -y;
                        y = ny; z = nz;
                    }
                    verts.Add(x); verts.Add(y); verts.Add(z);
                }

                // 记录该几何体在合并顶点数组里的区间（骨骼权重要按控制点号换算成全局顶点号）
                geoEntries.Add(new GeoEntry
                {
                    Id = ObjectId(geo),
                    BaseIndex = baseIndex,
                    VertexCount = localCount,
                    Legacy = legacyGeo.Contains(geo)
                });

                // 该几何体使用的材质（全局调色板下标）与逐多边形材质映射
                List<int> geoMats = MaterialsForGeometry(geo, matIds, connections, modelIds);
                int[] polyMats = ReadPolygonMaterials(geo);

                // 多边形索引 → 三角扇
                var fan = new List<int>();
                int polyIndex = 0;
                for (int i = 0; i < poly.Length; i++)
                {
                    int raw = (int)poly[i];
                    int cp = raw < 0 ? ~raw : raw;
                    if (cp < 0 || cp >= localCount) continue;
                    fan.Add(cp + baseIndex);
                    if (raw < 0)
                    {
                        int mat = MaterialForPolygon(geoMats, polyMats, polyIndex);
                        for (int k = 1; k + 1 < fan.Count; k++)
                        {
                            tris.Add(fan[0]);
                            tris.Add(fan[k]);
                            tris.Add(fan[k + 1]);
                            triMats.Add(mat);
                        }
                        fan.Clear();
                        polyIndex++;
                    }
                }
                if (fan.Count >= 3)
                {
                    int mat = MaterialForPolygon(geoMats, polyMats, polyIndex);
                    for (int k = 1; k + 1 < fan.Count; k++)
                    {
                        tris.Add(fan[0]);
                        tris.Add(fan[k]);
                        tris.Add(fan[k + 1]);
                        triMats.Add(mat);
                    }
                }

                float[] localNormals = ReadGeometryNormals(geo, poly, localCount, upAxis);
                if (localNormals == null)
                {
                    missingNormal = true;
                }
                else
                {
                    anyNormal = true;
                    norms.AddRange(localNormals);
                }
            }

            if (verts.Count < 9 || tris.Count < 3)
            {
                result.Error = "FBX 中没有可用的三角网格数据（顶点或面索引为空）。";
                return;
            }

            // GDI+ 视口逐三角面绘制，面数过多会卡死界面：明确拒绝而不是让编辑器假死
            const int MaxTriangles = 300000;
            if (tris.Count / 3 > MaxTriangles)
            {
                result.Error = "模型面数过多（" + (tris.Count / 3) + " 个三角面），当前视口最多支持 "
                    + MaxTriangles + " 个。请先在建模软件中减面后再导入。";
                return;
            }

            // 法线要么全部几何都有，要么整体丢弃，避免长度错位
            float[] normalArray = (anyNormal && !missingNormal && norms.Count == verts.Count) ? norms.ToArray() : null;
            float[] vArr = verts.ToArray();
            int[] tArr = tris.ToArray();

            // 修正整体绕序：FBX 转换后可能出现内翻模型，按体积 / 法线一致性翻转
            if (normalArray != null)
            {
                float agreement = 0f;
                for (int i = 0; i + 2 < tArr.Length; i += 3)
                {
                    float nx, ny, nz;
                    FaceNormal(vArr, tArr[i], tArr[i + 1], tArr[i + 2], out nx, out ny, out nz);
                    agreement += nx * normalArray[tArr[i] * 3]
                               + ny * normalArray[tArr[i] * 3 + 1]
                               + nz * normalArray[tArr[i] * 3 + 2];
                }
                if (agreement < 0f) FlipTriangles(tArr);
            }
            else
            {
                if (SignedVolume(vArr, tArr) < 0f) FlipTriangles(tArr);
            }

            // 蒙皮需要原始（未归一化）顶点，这里留一份副本
            result.RawVertices = (float[])vArr.Clone();

            float scale;
            float cx, cy, cz;
            result.UnitScale = Normalize(vArr, out scale, out cx, out cy, out cz);
            result.GeoEntries = geoEntries;
            result.Vertices = vArr;
            result.Triangles = tArr;
            result.Normals = normalArray;
            if (matInfos.Count > 0)
            {
                result.Materials = matInfos.ToArray();
                result.TriangleMaterials = triMats.ToArray();
            }
        }

        // ==================== 材质 ====================

        /// <summary>解析一个 Material 节点的 P 属性（DiffuseColor / Diffuse / Opacity / TransparencyFactor / EmissiveColor）</summary>
        private static MaterialInfo ParseMaterial(FbxNodeModel mat)
        {
            var info = new MaterialInfo { Name = ReadObjectName(mat) };
            var holders = new List<FbxNodeModel>();
            FbxNodeModel props70 = FindChild(mat, "Properties70");
            if (props70 != null) holders.Add(props70);
            FbxNodeModel props60 = FindChild(mat, "Properties60");
            if (props60 != null) holders.Add(props60);
            if (holders.Count == 0) return info;

            float[] diffuse = null, emissive = null;
            float? opacity = null, transparency = null;
            foreach (FbxNodeModel holder in holders)
            foreach (FbxNodeModel p in holder.Children)
            {
                if (p.Props.Count < 4) continue;
                bool modern = props70 != null && ReferenceEquals(holder, props70);
                if (modern && !string.Equals(p.Name, "P", StringComparison.OrdinalIgnoreCase)) continue;
                if (modern && p.Props.Count < 5) continue;
                string key = Convert.ToString(p.Props[0], CultureInfo.InvariantCulture);
                if (string.Equals(key, "DiffuseColor", StringComparison.OrdinalIgnoreCase))
                    diffuse = ReadColorProps(p) ?? diffuse;
                else if (string.Equals(key, "Diffuse", StringComparison.OrdinalIgnoreCase))
                    diffuse = diffuse ?? ReadColorProps(p);
                else if (string.Equals(key, "EmissiveColor", StringComparison.OrdinalIgnoreCase))
                    emissive = ReadColorProps(p) ?? emissive;
                else if (string.Equals(key, "Emissive", StringComparison.OrdinalIgnoreCase))
                    emissive = emissive ?? ReadColorProps(p);
                else if (string.Equals(key, "Opacity", StringComparison.OrdinalIgnoreCase))
                    opacity = ReadFloatProp(p);
                else if (string.Equals(key, "TransparencyFactor", StringComparison.OrdinalIgnoreCase))
                    transparency = ReadFloatProp(p);
            }

            if (diffuse != null)
            {
                info.R = Clamp01(diffuse[0]);
                info.G = Clamp01(diffuse[1]);
                info.B = Clamp01(diffuse[2]);
            }
            if (opacity.HasValue) info.A = Clamp01(opacity.Value);
            else if (transparency.HasValue) info.A = Clamp01(1f - transparency.Value);
            if (emissive != null)
            {
                info.EmissiveR = Clamp01(emissive[0]);
                info.EmissiveG = Clamp01(emissive[1]);
                info.EmissiveB = Clamp01(emissive[2]);
            }
            return info;
        }

        /// <summary>取 P 属性最后 3 个数值作为颜色分量</summary>
        private static float[] ReadColorProps(FbxNodeModel p)
        {
            var values = new List<float>();
            for (int i = p.Props.Count - 1; i >= 0 && values.Count < 3; i--)
            {
                float f;
                if (TryPropFloat(p.Props[i], out f)) values.Insert(0, f);
            }
            return values.Count == 3 ? values.ToArray() : null;
        }

        /// <summary>取 P 属性最后一个数值（Opacity 等标量）</summary>
        private static float? ReadFloatProp(FbxNodeModel p)
        {
            for (int i = p.Props.Count - 1; i >= 0; i--)
            {
                float f;
                if (TryPropFloat(p.Props[i], out f)) return f;
            }
            return null;
        }

        private static bool TryPropFloat(object prop, out float value)
        {
            value = 0f;
            if (prop == null) return false;
            if (prop is double) { value = (float)(double)prop; return true; }
            if (prop is float) { value = (float)prop; return true; }
            if (prop is long) { value = (long)prop; return true; }
            if (prop is int) { value = (int)prop; return true; }
            return false;
        }

        private static float Clamp01(float v)
        {
            return v < 0f ? 0f : (v > 1f ? 1f : v);
        }

        /// <summary>该几何体对应的材质列表（模型上的材质优先，其次几何体自身，最后单材质文件兜底）</summary>
        private static List<int> MaterialsForGeometry(FbxNodeModel geo, List<long> matIds,
            List<FbxConnection> connections, HashSet<long> modelIds)
        {
            var result = new List<int>();
            long geoId = ObjectId(geo);

            long modelId = 0;
            foreach (FbxConnection c in connections)
            {
                if (c.Type == "OO" && c.Child == geoId && modelIds.Contains(c.Parent))
                {
                    modelId = c.Parent;
                    break;
                }
            }

            if (modelId != 0)
                AddConnectedMaterials(result, modelId, matIds, connections);
            if (result.Count == 0)
                AddConnectedMaterials(result, geoId, matIds, connections);
            if (result.Count == 0 && matIds.Count == 1)
                result.Add(0);
            return result;
        }

        private static void AddConnectedMaterials(List<int> output, long targetId, List<long> matIds,
            List<FbxConnection> connections)
        {
            foreach (FbxConnection c in connections)
            {
                if (c.Type != "OO" || c.Parent != targetId) continue;
                int idx = matIds.IndexOf(c.Child);
                if (idx >= 0 && !output.Contains(idx)) output.Add(idx);
            }
        }

        /// <summary>LayerElementMaterial 的逐多边形材质下标（默认 ByPolygon / IndexToDirect）</summary>
        private static int[] ReadPolygonMaterials(FbxNodeModel geo)
        {
            var layers = new List<FbxNodeModel>();
            CollectNodes(geo, "LayerElementMaterial", layers);
            foreach (FbxNodeModel layer in layers)
            {
                double[] values = ReadArray(FindChild(layer, "Materials"));
                if (values == null || values.Length == 0) continue;
                var result = new int[values.Length];
                for (int i = 0; i < values.Length; i++) result[i] = (int)values[i];
                return result;
            }
            return null;
        }

        private static int MaterialForPolygon(List<int> geoMats, int[] polyMats, int polyIndex)
        {
            if (geoMats.Count == 0) return -1;
            if (polyMats != null && polyIndex >= 0 && polyIndex < polyMats.Length)
            {
                int local = polyMats[polyIndex];
                if (local >= 0 && local < geoMats.Count) return geoMats[local];
            }
            return geoMats[0];
        }

        /// <summary>读取 UpAxis（0=X / 1=Y / 2=Z），默认按 Y-up</summary>
        private static int ReadUpAxis(FbxNodeModel root)
        {
            var list = new List<FbxNodeModel>();
            CollectNodes(root, "GlobalSettings", list);
            foreach (FbxNodeModel gs in list)
            {
                int axis;
                if (TryReadIntProperty(gs, "UpAxis", out axis)) return axis;
            }
            return 1;
        }

        /// <summary>从 Properties70（P 节点）/ Properties60（Property 节点）里读取一个整数属性</summary>
        private static bool TryReadIntProperty(FbxNodeModel node, string key, out int value)
        {
            value = 0;
            var holders = new[] { FindChild(node, "Properties70"), FindChild(node, "Properties60") };
            foreach (FbxNodeModel holder in holders)
            {
                if (holder == null) continue;
                foreach (FbxNodeModel p in holder.Children)
                {
                    if (p.Props.Count == 0) continue;
                    if (!string.Equals(Convert.ToString(p.Props[0], CultureInfo.InvariantCulture), key,
                            StringComparison.OrdinalIgnoreCase)) continue;
                    for (int i = p.Props.Count - 1; i >= 0; i--)
                        if (TryPropInt(p.Props[i], out value)) return true;
                }
            }
            return false;
        }

        /// <summary>遍历 Properties70 / Properties60 的属性（键 → 末尾数值列表）</summary>
        private static void ForEachProperty(FbxNodeModel node, Action<string, List<double>> action)
        {
            if (node == null) return;
            foreach (string holderName in new[] { "Properties70", "Properties60" })
            {
                FbxNodeModel holder = FindChild(node, holderName);
                if (holder == null) continue;
                foreach (FbxNodeModel p in holder.Children)
                {
                    if (p.Props.Count == 0) continue;
                    string key = p.Props[0] as string;
                    if (string.IsNullOrEmpty(key)) continue;
                    var values = new List<double>();
                    for (int i = p.Props.Count - 1; i >= 0; i--)
                    {
                        if (!(p.Props[i] is double || p.Props[i] is int || p.Props[i] is long || p.Props[i] is float)) break;
                        values.Insert(0, Convert.ToDouble(p.Props[i], CultureInfo.InvariantCulture));
                        if (values.Count >= 4) break;
                    }
                    if (values.Count > 0) action(key, values);
                }
            }
        }

        /// <summary>按 MappingInformationType 把法线映射到控制点上（不支持时返回 null），并同步做轴向转换</summary>
        private static float[] ReadGeometryNormals(FbxNodeModel geo, double[] poly, int vertexCount, int upAxis)
        {
            float[] result = ReadGeometryNormalsRaw(geo, poly, vertexCount);
            if (result != null && upAxis == 2) ConvertNormalsZUp(result);
            return result;
        }

        private static float[] ReadGeometryNormalsRaw(FbxNodeModel geo, double[] poly, int vertexCount)
        {
            var layers = new List<FbxNodeModel>();
            CollectNodes(geo, "LayerElementNormal", layers);
            foreach (FbxNodeModel layer in layers)
            {
                double[] normals = ReadArray(FindChild(layer, "Normals"));
                if (normals == null || normals.Length < 3) continue;

                string mapping = ReadStringProp(FindChild(layer, "MappingInformationType"));
                string reference = ReadStringProp(FindChild(layer, "ReferenceInformationType"));
                var result = new float[vertexCount * 3];

                if (string.Equals(reference, "IndexToDirect", StringComparison.OrdinalIgnoreCase))
                {
                    double[] idx = ReadArray(FindChild(layer, "NormalsIndex"));
                    if (idx == null) continue;
                    if (string.Equals(mapping, "ByPolygonVertex", StringComparison.OrdinalIgnoreCase))
                    {
                        for (int i = 0; i < poly.Length && i < idx.Length; i++)
                        {
                            int raw = (int)poly[i];
                            int cp = raw < 0 ? ~raw : raw;
                            int ni = (int)idx[i];
                            if (cp < 0 || cp >= vertexCount || ni < 0 || (ni * 3 + 2) >= normals.Length) continue;
                            result[cp * 3] = (float)normals[ni * 3];
                            result[cp * 3 + 1] = (float)normals[ni * 3 + 1];
                            result[cp * 3 + 2] = (float)normals[ni * 3 + 2];
                        }
                        return result;
                    }
                    if (string.Equals(mapping, "ByControlPoint", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(mapping, "ByVertice", StringComparison.OrdinalIgnoreCase))
                    {
                        int n = Math.Min(vertexCount, idx.Length);
                        for (int v = 0; v < n; v++)
                        {
                            int ni = (int)idx[v];
                            if (ni < 0 || (ni * 3 + 2) >= normals.Length) continue;
                            result[v * 3] = (float)normals[ni * 3];
                            result[v * 3 + 1] = (float)normals[ni * 3 + 1];
                            result[v * 3 + 2] = (float)normals[ni * 3 + 2];
                        }
                        return result;
                    }
                    continue;
                }

                if (string.Equals(mapping, "ByPolygonVertex", StringComparison.OrdinalIgnoreCase))
                {
                    for (int i = 0; i < poly.Length && (i * 3 + 2) < normals.Length; i++)
                    {
                        int raw = (int)poly[i];
                        int cp = raw < 0 ? ~raw : raw;
                        if (cp < 0 || cp >= vertexCount) continue;
                        result[cp * 3] = (float)normals[i * 3];
                        result[cp * 3 + 1] = (float)normals[i * 3 + 1];
                        result[cp * 3 + 2] = (float)normals[i * 3 + 2];
                    }
                    return result;
                }

                if (normals.Length >= vertexCount * 3)
                {
                    for (int i = 0; i < vertexCount * 3; i++) result[i] = (float)normals[i];
                    return result;
                }
            }
            return null;
        }

        /// <summary>法线与顶点使用同一套 Z-up → Y-up 变换：(x, y, z) → (x, z, -y)</summary>
        private static void ConvertNormalsZUp(float[] normals)
        {
            for (int i = 0; i + 2 < normals.Length; i += 3)
            {
                float y = normals[i + 1];
                normals[i + 1] = normals[i + 2];
                normals[i + 2] = -y;
            }
        }

        private static void FaceNormal(float[] v, int a, int b, int c, out float nx, out float ny, out float nz)
        {
            float ux = v[b * 3] - v[a * 3], uy = v[b * 3 + 1] - v[a * 3 + 1], uz = v[b * 3 + 2] - v[a * 3 + 2];
            float wx = v[c * 3] - v[a * 3], wy = v[c * 3 + 1] - v[a * 3 + 1], wz = v[c * 3 + 2] - v[a * 3 + 2];
            nx = uy * wz - uz * wy;
            ny = uz * wx - ux * wz;
            nz = ux * wy - uy * wx;
            float len = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (len > 1e-9f) { nx /= len; ny /= len; nz /= len; }
        }

        private static float SignedVolume(float[] v, int[] tris)
        {
            double vol = 0.0;
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                double ax = v[a * 3], ay = v[a * 3 + 1], az = v[a * 3 + 2];
                double bx = v[b * 3], by = v[b * 3 + 1], bz = v[b * 3 + 2];
                double cx = v[c * 3], cy = v[c * 3 + 1], cz = v[c * 3 + 2];
                vol += ax * (by * cz - bz * cy) + ay * (bz * cx - bx * cz) + az * (bx * cy - by * cx);
            }
            return vol > 0 ? 1f : (vol < 0 ? -1f : 0f);
        }

        private static void FlipTriangles(int[] tris)
        {
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int t = tris[i + 1];
                tris[i + 1] = tris[i + 2];
                tris[i + 2] = t;
            }
        }

        /// <summary>包围盒居中 + 底部贴地 + 最大边缩放为 1，避免模型过大过小或沉到地面以下；返回使用的缩放系数</summary>
        private static float Normalize(float[] v)
        {
            float scale, cx, cy, cz;
            return Normalize(v, out scale, out cx, out cy, out cz);
        }

        /// <summary>同上，另外输出归一化参数（蒙皮计算结果需要套用同一套变换）</summary>
        private static float Normalize(float[] v, out float scale, out float cx, out float cy, out float cz)
        {
            float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
            for (int i = 0; i + 2 < v.Length; i += 3)
            {
                if (v[i] < minX) minX = v[i];
                if (v[i] > maxX) maxX = v[i];
                if (v[i + 1] < minY) minY = v[i + 1];
                if (v[i + 1] > maxY) maxY = v[i + 1];
                if (v[i + 2] < minZ) minZ = v[i + 2];
                if (v[i + 2] > maxZ) maxZ = v[i + 2];
            }
            cx = (minX + maxX) * 0.5f;
            cz = (minZ + maxZ) * 0.5f;
            cy = minY;
            float extent = Math.Max(maxX - minX, Math.Max(maxY - minY, maxZ - minZ));
            scale = extent > 1e-6f ? 1f / extent : 1f;
            for (int i = 0; i + 2 < v.Length; i += 3)
            {
                v[i] = (v[i] - cx) * scale;
                v[i + 1] = (v[i + 1] - cy) * scale;
                v[i + 2] = (v[i + 2] - cz) * scale;
            }
            return scale;
        }

        // ==================== 对象图 / 连接关系 ====================

        private sealed class FbxConnection
        {
            public string Type = "OO";
            public long Child;
            public long Parent;
            public string Property;
        }

        private static long ObjectId(FbxNodeModel node)
        {
            if (node == null || node.Props.Count == 0) return 0;
            return ObjectIdFromProp(node.Props[0]);
        }

        /// <summary>
        /// 对象 id：新版是数字，旧版 FBX 6.x 是字符串（形如 "Hips\0\u0001Model"），
        /// 用 FNV-1a 折成稳定的 long，保证连接关系两端能对上。
        /// </summary>
        private static long ObjectIdFromProp(object prop)
        {
            long id;
            if (TryPropLong(prop, out id)) return id;
            string s = prop as string;
            if (s == null) return 0;
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < s.Length; i++)
            {
                h ^= (byte)(s[i] & 0xFF);
                h *= 1099511628211UL;
                h ^= (byte)(s[i] >> 8);
                h *= 1099511628211UL;
            }
            long v = (long)(h & 0x7FFFFFFFFFFFFFFFUL);
            return v == 0 ? 1 : v;
        }

        /// <summary>旧版 FBX 6.x 的对象 id 字符串里带 "名称\0\u0001类型"，显示名取 \0 之前的部分</summary>
        private static string LegacyObjectName(FbxNodeModel node)
        {
            if (node == null || node.Props.Count == 0) return "";
            string s = node.Props[0] as string;
            if (string.IsNullOrEmpty(s)) return "";
            int i = s.IndexOf('\0');
            return i > 0 ? s.Substring(0, i) : s;
        }

        private static bool IsLegacyObjects(FbxNodeModel root)
        {
            var sections = new List<FbxNodeModel>();
            CollectNodes(root, "Objects", sections);
            foreach (FbxNodeModel sec in sections)
                foreach (FbxNodeModel c in sec.Children)
                    if (c.Props.Count > 0 && c.Props[0] is string) return true;
            return false;
        }

        /// <summary>Props[1] 形如 "Material::Wood" / "AnimCurveNode::T" / "Model::Box"，取出 :: 之后的名称</summary>
        private static string ReadObjectName(FbxNodeModel node)
        {
            if (node == null || node.Props.Count < 2) return "";
            if (node.Props[0] is string)
            {
                // 旧版 FBX 6.x：名称与类型拼在 Props[0] 里
                string legacy = LegacyObjectName(node);
                if (!string.IsNullOrEmpty(legacy)) return legacy;
            }
            string s = Convert.ToString(node.Props[1], CultureInfo.InvariantCulture) ?? "";
            int i = s.IndexOf("::", StringComparison.Ordinal);
            return i >= 0 ? s.Substring(i + 2) : s;
        }

        private static List<FbxNodeModel> CollectObjects(FbxNodeModel root, string type)
        {
            var list = new List<FbxNodeModel>();
            // 二进制 FBX 可能被拆成多个 Objects 段（网格段与骨骼段分开），必须全部扫描
            var sections = new List<FbxNodeModel>();
            CollectNodes(root, "Objects", sections);
            foreach (FbxNodeModel objects in sections)
            {
                foreach (FbxNodeModel c in objects.Children)
                    if (string.Equals(c.Name, type, StringComparison.OrdinalIgnoreCase)) list.Add(c);
            }
            return list;
        }

        private static List<FbxConnection> ReadConnections(FbxNodeModel root)
        {
            var list = new List<FbxConnection>();
            FbxNodeModel conn = FindChild(root, "Connections");
            if (conn == null) return list;
            foreach (FbxNodeModel c in conn.Children)
            {
                // 新版是 "C"，旧版 FBX 6.x 是 "Connect"
                if (!string.Equals(c.Name, "C", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(c.Name, "Connect", StringComparison.OrdinalIgnoreCase)) continue;
                if (c.Props.Count < 3) continue;
                long child = ObjectIdFromProp(c.Props[1]);
                long parent = ObjectIdFromProp(c.Props[2]);
                if (child == 0 || parent == 0) continue;
                list.Add(new FbxConnection
                {
                    Type = Convert.ToString(c.Props[0], CultureInfo.InvariantCulture) ?? "OO",
                    Child = child,
                    Parent = parent,
                    Property = c.Props.Count > 3 ? Convert.ToString(c.Props[3], CultureInfo.InvariantCulture) : null
                });
            }
            return list;
        }

        private static bool TryPropLong(object prop, out long value)
        {
            value = 0;
            if (prop == null) return false;
            if (prop is long) { value = (long)prop; return true; }
            if (prop is int) { value = (int)prop; return true; }
            if (prop is short) { value = (short)prop; return true; }
            string s = Convert.ToString(prop, CultureInfo.InvariantCulture);
            return long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        // ==================== 对象级关键帧动画 ====================

        /// <summary>FBX 时间戳：每秒 46186158000 个 tick</summary>
        private const double FbxTicksPerSecond = 46186158000.0;

        /// <summary>
        /// 解析 AnimationCurveNode（名字里的 T / R / S 表示平移 / 旋转 / 缩放）与 KeyTime/KeyValueFloat 曲线，
        /// 按目标模型合并成一个剪辑。骨骼蒙皮动画不在支持范围内（只作用在挂载的物体 Transform 上）。
        /// </summary>
        private static void BuildAnimations(FbxNodeModel root, ImportResult result)
        {
            var curveNodes = CollectObjects(root, "AnimationCurveNode");
            if (curveNodes.Count == 0) return;
            var curves = CollectObjects(root, "AnimationCurve");
            if (curves.Count == 0) return;

            var curveById = new Dictionary<long, FbxNodeModel>();
            foreach (FbxNodeModel c in curves) curveById[ObjectId(c)] = c;
            var curveNodeIds = new HashSet<long>();
            foreach (FbxNodeModel c in curveNodes) curveNodeIds.Add(ObjectId(c));

            var connections = ReadConnections(root);
            var modelIds = new HashSet<long>();
            foreach (FbxNodeModel m in CollectObjects(root, "Model")) modelIds.Add(ObjectId(m));
            // 骨骼 / 模型的父子关系（用于找出层级最靠上的物体）
            var modelParent = new Dictionary<long, long>();
            foreach (FbxConnection c in connections)
            {
                if (c.Type != "OO" || !modelIds.Contains(c.Child) || !modelIds.Contains(c.Parent)) continue;
                if (!modelParent.ContainsKey(c.Child)) modelParent[c.Child] = c.Parent;
            }

            // 曲线 → 曲线节点（OP 连接，属性名 d|X / d|Y / d|Z）
            var curveToNode = new Dictionary<long, KeyValuePair<long, string>>();
            // 曲线节点 → 目标模型（FBX 里是 OP 连接，属性名 Lcl Translation / Rotation / Scaling；少数导出器用 OO）
            var nodeToModel = new Dictionary<long, long>();
            var nodeProperty = new Dictionary<long, char>();
            foreach (FbxConnection c in connections)
            {
                if (c.Type == "OP" && curveById.ContainsKey(c.Child) && curveNodeIds.Contains(c.Parent))
                {
                    curveToNode[c.Child] = new KeyValuePair<long, string>(c.Parent, c.Property ?? "");
                }
                else if (c.Type == "OP" && curveNodeIds.Contains(c.Child) && modelIds.Contains(c.Parent))
                {
                    if (!nodeToModel.ContainsKey(c.Child)) nodeToModel[c.Child] = c.Parent;
                    char p = TrackPropertyFromConnection(c.Property);
                    if (p != '\0' && !nodeProperty.ContainsKey(c.Child)) nodeProperty[c.Child] = p;
                }
                else if (c.Type == "OO" && curveNodeIds.Contains(c.Child) && modelIds.Contains(c.Parent)
                    && !nodeToModel.ContainsKey(c.Child))
                {
                    nodeToModel[c.Child] = c.Parent;
                }
            }

            // 按目标模型分组，优先取层级最靠上的模型（骨骼动画只取根骨骼，避免把全身骨骼位移叠加到整个模型上）
            var groups = new Dictionary<long, List<FbxNodeModel>>();
            foreach (FbxNodeModel cn in curveNodes)
            {
                long modelId;
                if (!nodeToModel.TryGetValue(ObjectId(cn), out modelId) || modelId == 0) continue;
                List<FbxNodeModel> group;
                if (!groups.TryGetValue(modelId, out group))
                {
                    group = new List<FbxNodeModel>();
                    groups[modelId] = group;
                }
                group.Add(cn);
            }
            if (groups.Count == 0) return;

            List<FbxNodeModel> best = null;
            int bestDepth = int.MaxValue;
            foreach (KeyValuePair<long, List<FbxNodeModel>> kv in groups)
            {
                int depth = ModelDepth(kv.Key, modelParent);
                if (best == null || depth < bestDepth || (depth == bestDepth && kv.Value.Count > best.Count))
                {
                    best = kv.Value;
                    bestDepth = depth;
                }
            }
            if (best == null) return;

            int upAxis = ReadUpAxis(root);
            var tracks = new List<AnimationTrackInfo>();
            float length = 0f;

            foreach (FbxNodeModel cn in best)
            {
                char property;
                if (!nodeProperty.TryGetValue(ObjectId(cn), out property))
                    property = TrackPropertyFromName(ReadObjectName(cn));
                if (property == '\0') continue;   // 无法判断是平移/旋转/缩放时宁可不播，也不要把角度当成位移

                var channels = new AnimationCurveInfo[3];
                foreach (KeyValuePair<long, KeyValuePair<long, string>> kv in curveToNode)
                {
                    if (kv.Value.Key != ObjectId(cn)) continue;
                    int axis = AxisOfCurveProperty(kv.Value.Value);
                    if (axis < 0)
                    {
                        axis = 0;
                        while (axis < 3 && channels[axis] != null) axis++;
                        if (axis >= 3) continue;
                    }
                    AnimationCurveInfo info = ParseCurve(curveById[kv.Key]);
                    if (info != null) channels[axis] = info;
                }
                if (channels[0] == null && channels[1] == null && channels[2] == null) continue;

                // 缺省通道按“无变化”补齐（缩放 1，平移/旋转 0）
                float neutral = property == 'S' ? 1f : 0f;
                bool keyed = false;
                for (int a = 0; a < 3; a++)
                {
                    if (channels[a] != null) { keyed = true; continue; }
                    channels[a] = new AnimationCurveInfo
                    {
                        Times = new float[0],
                        Values = new float[0],
                        Default = neutral
                    };
                }
                // 直接播放骨骼的绝对局部旋转会把模型拧成麻花，这里把曲线重定到首帧：
                // 平移/旋转取增量，缩放取相对倍率，这样既支持普通物体动画，也能近似表现骨骼根运动。
                if (keyed)
                {
                    channels[0] = RebaseCurve(channels[0], property == 'S');
                    channels[1] = RebaseCurve(channels[1], property == 'S');
                    channels[2] = RebaseCurve(channels[2], property == 'S');
                }

                // 与网格一致做 Z-up → Y-up：平移/旋转 (x, y, z) → (x, z, -y)，缩放只交换轴
                if (upAxis == 2)
                {
                    AnimationCurveInfo oldY = channels[1];
                    channels[1] = channels[2];
                    channels[2] = property == 'S' ? oldY : NegateCurve(oldY);
                }
                if (property == 'T')
                {
                    channels[0] = ScaleCurve(channels[0], result.UnitScale);
                    channels[1] = ScaleCurve(channels[1], result.UnitScale);
                    channels[2] = ScaleCurve(channels[2], result.UnitScale);
                }

                tracks.Add(new AnimationTrackInfo
                {
                    Property = property.ToString(),
                    X = channels[0],
                    Y = channels[1],
                    Z = channels[2]
                });

                for (int a = 0; a < 3; a++)
                {
                    float[] times = channels[a].Times;
                    if (times != null && times.Length > 0 && times[times.Length - 1] > length)
                        length = times[times.Length - 1];
                }
            }
            if (tracks.Count == 0) return;

            string clipName = "Take 001";
            var stacks = CollectObjects(root, "AnimationStack");
            if (stacks.Count > 0)
            {
                string n = ReadObjectName(stacks[0]);
                if (!string.IsNullOrEmpty(n)) clipName = n;
            }
            // 部分导出器会把类型名拼进剪辑名（如 "Take 001AnimStack"），去掉尾巴
            if (clipName.Length > 9 && clipName.EndsWith("AnimStack", StringComparison.OrdinalIgnoreCase))
                clipName = clipName.Substring(0, clipName.Length - 9).Trim();
            if (length < 0.001f) length = 0.001f;

            result.Animations = new[]
            {
                new AnimationClipInfo { Name = clipName, Length = length, Tracks = tracks.ToArray() }
            };
        }

        private static int AxisOfCurveProperty(string prop)
        {
            if (string.IsNullOrEmpty(prop)) return -1;
            char c = char.ToUpperInvariant(prop[prop.Length - 1]);
            if (c == 'X') return 0;
            if (c == 'Y') return 1;
            if (c == 'Z') return 2;
            return -1;
        }

        /// <summary>模型在骨骼层级里的深度（0 = 最上层）</summary>
        private static int ModelDepth(long id, Dictionary<long, long> parents)
        {
            int depth = 0;
            long cur = id;
            for (int i = 0; i < 64; i++)
            {
                long p;
                if (!parents.TryGetValue(cur, out p) || p == 0 || p == cur) break;
                cur = p;
                depth++;
            }
            return depth;
        }

        /// <summary>从曲线节点名称判断轨道类型：TAnimCurveNode / RAnimCurveNode / SAnimCurveNode / "AnimCurveNode::T"；无法判断返回 '\0'</summary>
        private static char TrackPropertyFromName(string name)
        {
            if (string.IsNullOrEmpty(name)) return '\0';
            if (name.Length > 1
                && (name[0] == 'T' || name[0] == 'R' || name[0] == 'S')
                && name.IndexOf("AnimCurveNode", StringComparison.OrdinalIgnoreCase) > 0)
                return name[0];
            char last = char.ToUpperInvariant(name[name.Length - 1]);
            if (last == 'T' || last == 'R' || last == 'S') return last;
            return '\0';
        }

        /// <summary>从曲线节点 → 模型的 OP 连接属性名判断轨道类型（Lcl Translation / Lcl Rotation / Lcl Scaling）</summary>
        private static char TrackPropertyFromConnection(string prop)
        {
            if (string.IsNullOrEmpty(prop)) return '\0';
            if (prop.IndexOf("Translation", StringComparison.OrdinalIgnoreCase) >= 0) return 'T';
            if (prop.IndexOf("Rotation", StringComparison.OrdinalIgnoreCase) >= 0) return 'R';
            if (prop.IndexOf("Scaling", StringComparison.OrdinalIgnoreCase) >= 0) return 'S';
            return '\0';
        }

        /// <summary>把曲线重定到首帧：平移/旋转取增量，缩放取相对倍率（结果从 0 / 1 开始）</summary>
        private static AnimationCurveInfo RebaseCurve(AnimationCurveInfo src, bool divide)
        {
            if (src == null) return null;
            var info = new AnimationCurveInfo
            {
                Times = src.Times,
                Default = divide ? 1f : 0f
            };
            if (src.Values == null || src.Values.Length == 0) return info;

            info.Values = new float[src.Values.Length];
            if (divide)
            {
                float first = src.Values[0];
                float inv = Math.Abs(first) > 1e-6f ? 1f / first : 1f;
                for (int i = 0; i < src.Values.Length; i++) info.Values[i] = src.Values[i] * inv;
            }
            else
            {
                float first = src.Values[0];
                for (int i = 0; i < src.Values.Length; i++) info.Values[i] = src.Values[i] - first;
            }
            return info;
        }

        /// <summary>读取 AnimationCurve 的 KeyTime（tick → 秒）与 KeyValueFloat</summary>
        private static AnimationCurveInfo ParseCurve(FbxNodeModel curve)
        {
            if (curve == null) return null;
            double[] keys = ReadArray(FindChild(curve, "KeyTime"));
            double[] vals = ReadArray(FindChild(curve, "KeyValueFloat"));
            if (keys == null || vals == null) return null;
            int n = Math.Min(keys.Length, vals.Length);
            if (n <= 0) return null;

            var times = new float[n];
            var values = new float[n];
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)(keys[i] / FbxTicksPerSecond);
                if (count > 0 && t <= times[count - 1]) t = times[count - 1] + 1e-5f;
                times[count] = t;
                values[count] = (float)vals[i];
                count++;
            }
            var info = new AnimationCurveInfo { Times = times, Values = values };
            FbxNodeModel def = FindChild(curve, "Default");
            if (def != null && def.Props.Count > 0)
            {
                float dv;
                if (TryPropFloat(def.Props[0], out dv)) info.Default = dv;
            }
            return info;
        }

        private static AnimationCurveInfo NegateCurve(AnimationCurveInfo src)
        {
            if (src == null) return null;
            var info = new AnimationCurveInfo { Times = src.Times, Default = -src.Default };
            if (src.Values != null)
            {
                info.Values = new float[src.Values.Length];
                for (int i = 0; i < src.Values.Length; i++) info.Values[i] = -src.Values[i];
            }
            return info;
        }

        private static AnimationCurveInfo ScaleCurve(AnimationCurveInfo src, float scale)
        {
            if (src == null) return null;
            if (Math.Abs(scale - 1f) < 1e-9f) return src;
            var info = new AnimationCurveInfo { Times = src.Times, Default = src.Default * scale };
            if (src.Values != null)
            {
                info.Values = new float[src.Values.Length];
                for (int i = 0; i < src.Values.Length; i++) info.Values[i] = src.Values[i] * scale;
            }
            return info;
        }

        // ==================== 节点树工具 ====================

        private static void CollectNodes(FbxNodeModel node, string name, List<FbxNodeModel> output)
        {
            if (node == null) return;
            if (string.Equals(node.Name, name, StringComparison.OrdinalIgnoreCase)) output.Add(node);
            foreach (FbxNodeModel c in node.Children) CollectNodes(c, name, output);
        }

        private static FbxNodeModel FindChild(FbxNodeModel node, string name)
        {
            foreach (FbxNodeModel c in node.Children)
                if (string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        private static string ReadStringProp(FbxNodeModel node)
        {
            if (node == null || node.Props.Count == 0) return null;
            return node.Props[0] as string;
        }

        private static bool TryPropInt(object prop, out int value)
        {
            value = 0;
            if (prop == null) return false;
            try
            {
                if (prop is int) { value = (int)prop; return true; }
                if (prop is long) { value = (int)(long)prop; return true; }
                if (prop is short) { value = (short)prop; return true; }
                if (prop is double) { value = (int)(double)prop; return true; }
                if (prop is float) { value = (int)(float)prop; return true; }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// 读取数据数组：二进制里是属性数组，ASCII 里是子节点 a 的数值列表，
        /// 旧版 FBX 6.x 则把每个数值拆成一个个独立属性，全部数值属性即为数组。
        /// </summary>
        private static double[] ReadArray(FbxNodeModel node)
        {
            if (node == null) return null;
            foreach (object p in node.Props)
            {
                Array arr = p as Array;
                if (arr != null) return ToDoubles(arr);
            }
            FbxNodeModel a = FindChild(node, "a");
            if (a != null && a.Props.Count > 0) return PropsToDoubles(a.Props);
            return PropsToDoubles(node.Props);
        }

        /// <summary>把全是数字的属性列表转成 double[]；遇到非数字属性返回 null</summary>
        private static double[] PropsToDoubles(List<object> props)
        {
            if (props.Count == 0) return null;
            var list = new double[props.Count];
            for (int i = 0; i < props.Count; i++)
            {
                object p = props[i];
                if (p is double) list[i] = (double)p;
                else if (p is float) list[i] = (float)p;
                else if (p is long) list[i] = (long)p;
                else if (p is int) list[i] = (int)p;
                else if (p is short) list[i] = (short)p;
                else if (p is bool) list[i] = ((bool)p) ? 1 : 0;
                else
                {
                    double d;
                    if (!double.TryParse(Convert.ToString(p, CultureInfo.InvariantCulture),
                            NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return null;
                    list[i] = d;
                }
            }
            return list;
        }

        private static double[] ToDoubles(Array arr)
        {
            var result = new double[arr.Length];
            for (int i = 0; i < arr.Length; i++)
                result[i] = Convert.ToDouble(arr.GetValue(i), CultureInfo.InvariantCulture);
            return result;
        }

        // ==================== 骨骼蒙皮（旧版 FBX 6.x） ====================

        /// <summary>
        /// 组装骨骼蒙皮：骨骼层级 + 静止姿态局部变换 + 绑定姿态逆矩阵 + 逐顶点权重。
        /// 只对旧版（网格内嵌在 Model 中）生效；新版 FBX 的蒙皮保持原来的静态显示。
        /// </summary>
        private static void BuildSkin(FbxNodeModel root, ImportResult result)
        {
            if (result.GeoEntries == null || result.RawVertices == null || result.RawVertices.Length == 0) return;
            bool legacy = false;
            foreach (GeoEntry g in result.GeoEntries) if (g.Legacy) legacy = true;
            if (!legacy) return;

            var boneNodes = new List<FbxNodeModel>();
            foreach (FbxNodeModel m in CollectObjects(root, "Model"))
                if (FindChild(m, "Vertices") == null) boneNodes.Add(m);
            if (boneNodes.Count == 0) return;

            var boneIds = new HashSet<long>();
            var idToNode = new Dictionary<long, FbxNodeModel>();
            foreach (FbxNodeModel b in boneNodes)
            {
                long id = ObjectId(b);
                boneIds.Add(id);
                idToNode[id] = b;
            }

            var connections = ReadConnections(root);
            var parentId = new Dictionary<long, long>();
            foreach (FbxConnection c in connections)
            {
                if (c.Type != "OO") continue;
                if (!boneIds.Contains(c.Child) || !boneIds.Contains(c.Parent)) continue;
                if (!parentId.ContainsKey(c.Child)) parentId[c.Child] = c.Parent;
            }

            // 拓扑排序：父骨骼排在子骨骼前面（求值时可顺序计算）
            var order = new List<long>();
            var state = new Dictionary<long, int>();
            foreach (FbxNodeModel b in boneNodes) VisitBone(ObjectId(b), parentId, state, order);
            if (order.Count == 0) return;

            int boneCount = order.Count;
            var skin = new SkinInfo
            {
                BoneNames = new string[boneCount],
                BoneParents = new int[boneCount],
                RestT = new float[boneCount * 3],
                RestR = new float[boneCount * 3],
                RestS = new float[boneCount * 3],
                PreRotation = new float[boneCount * 3],
                RotationOrder = new int[boneCount],
                InverseBind = new float[boneCount * 16],
                RestVertices = (float[])result.RawVertices.Clone(),
                UpAxis = ReadUpAxis(root)
            };

            var boneIndex = new Dictionary<long, int>();
            var localRest = new float[boneCount * 16];
            for (int i = 0; i < boneCount; i++)
            {
                long id = order[i];
                boneIndex[id] = i;
                FbxNodeModel node = idToNode[id];
                skin.BoneNames[i] = ReadObjectName(node);
                skin.BoneParents[i] = -1;
                skin.RestS[i * 3] = skin.RestS[i * 3 + 1] = skin.RestS[i * 3 + 2] = 1f;
                ForEachProperty(node, (key, values) =>
                {
                    if (string.Equals(key, "Lcl Translation", StringComparison.OrdinalIgnoreCase)) Copy3(values, skin.RestT, i * 3);
                    else if (string.Equals(key, "Lcl Rotation", StringComparison.OrdinalIgnoreCase)) Copy3(values, skin.RestR, i * 3);
                    else if (string.Equals(key, "Lcl Scaling", StringComparison.OrdinalIgnoreCase)) Copy3(values, skin.RestS, i * 3);
                    else if (string.Equals(key, "PreRotation", StringComparison.OrdinalIgnoreCase)) Copy3(values, skin.PreRotation, i * 3);
                    else if (string.Equals(key, "RotationOrder", StringComparison.OrdinalIgnoreCase))
                        skin.RotationOrder[i] = (int)values[values.Count - 1];
                });
                ComposeLocal(skin.RestT, skin.RestR, skin.RestS, skin.PreRotation, skin.RotationOrder[i], i, localRest);
            }

            // 绑定姿态 = 静止姿态的世界矩阵，求逆得到绑定逆矩阵
            var world = new float[boneCount * 16];
            for (int i = 0; i < boneCount; i++)
            {
                long id = order[i];
                long pid;
                int pi = -1;
                if (parentId.TryGetValue(id, out pid) && boneIndex.TryGetValue(pid, out pi))
                {
                    skin.BoneParents[i] = pi;
                    Multiply(world, (pi * 16), localRest, i * 16, world, i * 16);
                }
                else
                {
                    Array.Copy(localRest, i * 16, world, i * 16, 16);
                }
                Invert(world, i * 16, skin.InverseBind, i * 16);
            }

            // 权重
            int vertexCount = skin.RestVertices.Length / 3;
            skin.VertexBones = new int[vertexCount * 4];
            skin.VertexWeights = new float[vertexCount * 4];
            for (int i = 0; i < skin.VertexBones.Length; i++) skin.VertexBones[i] = -1;

            var clusterIds = new HashSet<long>();
            var clusterNodes = new List<FbxNodeModel>();
            foreach (FbxNodeModel d in CollectObjects(root, "Deformer"))
            {
                if (FindChild(d, "Indexes") == null || FindChild(d, "Weights") == null) continue;
                clusterNodes.Add(d);
                clusterIds.Add(ObjectId(d));
            }

            // Cluster → 骨骼（OO 连接：骨骼为子、Cluster 为父）
            var clusterBone = new Dictionary<long, long>();
            var clusterSkin = new Dictionary<long, long>();
            foreach (FbxConnection c in connections)
            {
                if (c.Type != "OO") continue;
                if (boneIds.Contains(c.Child) && clusterIds.Contains(c.Parent) && !clusterBone.ContainsKey(c.Parent))
                    clusterBone[c.Parent] = c.Child;
                else if (boneIds.Contains(c.Parent) && clusterIds.Contains(c.Child) && !clusterBone.ContainsKey(c.Child))
                    clusterBone[c.Child] = c.Parent;
                if (clusterIds.Contains(c.Child)) clusterSkin[c.Child] = c.Parent;
            }

            GeoEntry only = result.GeoEntries.Count == 1 ? result.GeoEntries[0] : null;
            foreach (FbxNodeModel cluster in clusterNodes)
            {
                long cid = ObjectId(cluster);
                long boneId;
                int bi;
                if (!clusterBone.TryGetValue(cid, out boneId) || !boneIndex.TryGetValue(boneId, out bi)) continue;

                GeoEntry entry = only;
                if (entry == null)
                {
                    long skinId;
                    if (clusterSkin.TryGetValue(cid, out skinId))
                    {
                        foreach (FbxConnection c in connections)
                        {
                            if (c.Type != "OO") continue;
                            long other = c.Child == skinId ? c.Parent : (c.Parent == skinId ? c.Child : 0);
                            if (other == 0) continue;
                            foreach (GeoEntry g in result.GeoEntries)
                                if (g.Id == other) { entry = g; break; }
                            if (entry != null) break;
                        }
                    }
                }
                if (entry == null) continue;

                double[] indexes = ReadArray(FindChild(cluster, "Indexes"));
                double[] weights = ReadArray(FindChild(cluster, "Weights"));
                if (indexes == null || weights == null) continue;
                int n = Math.Min(indexes.Length, weights.Length);
                for (int k = 0; k < n; k++)
                {
                    int cp = entry.BaseIndex + (int)indexes[k];
                    if (cp < 0 || cp >= vertexCount) continue;
                    AddInfluence(skin.VertexBones, skin.VertexWeights, cp, bi, (float)weights[k]);
                }
            }
            NormalizeInfluences(skin.VertexBones, skin.VertexWeights, vertexCount);

            skin.NormalizeScale = result.UnitScale;
            NormalizeOffsets(result, skin);
            result.Skin = skin;
        }

        private static void VisitBone(long id, Dictionary<long, long> parentId, Dictionary<long, int> state, List<long> order)
        {
            int s;
            if (state.TryGetValue(id, out s) && s != 0) return;
            state[id] = 1;
            long pid;
            if (parentId.TryGetValue(id, out pid) && pid != 0)
            {
                int ps;
                if (!state.TryGetValue(pid, out ps) || ps == 0) VisitBone(pid, parentId, state, order);
            }
            state[id] = 2;
            order.Add(id);
        }

        private static void Copy3(List<double> src, float[] dst, int offset)
        {
            if (src.Count < 3) return;
            dst[offset] = (float)src[src.Count - 3];
            dst[offset + 1] = (float)src[src.Count - 2];
            dst[offset + 2] = (float)src[src.Count - 1];
        }

        /// <summary>按 FBX 规则组装局部矩阵：T * PreRotation * Rotation * Scaling</summary>
        private static void ComposeLocal(float[] t, float[] r, float[] s, float[] pre, int rotationOrder, int index, float[] dst)
        {
            float[] mT = Identity();
            mT[3] = t[index * 3]; mT[7] = t[index * 3 + 1]; mT[11] = t[index * 3 + 2];
            float[] mPre = EulerMatrix(pre[index * 3], pre[index * 3 + 1], pre[index * 3 + 2], rotationOrder);
            float[] mR = EulerMatrix(r[index * 3], r[index * 3 + 1], r[index * 3 + 2], rotationOrder);
            float[] mS = Identity();
            mS[0] = s[index * 3]; mS[5] = s[index * 3 + 1]; mS[10] = s[index * 3 + 2];
            float[] tmp = new float[16];
            Multiply(mT, 0, mPre, 0, tmp, 0);
            Multiply(tmp, 0, mR, 0, dst, index * 16);
            Multiply(dst, index * 16, mS, 0, dst, index * 16);
        }

        private static readonly string[] EulerOrderNames = { "XYZ", "XZY", "YZX", "YXZ", "ZXY", "ZYX", "XYZ" };

        /// <summary>角度制欧拉角 → 4x4 旋转矩阵（FBX RotationOrder：0=XYZ ... 5=ZYX）</summary>
        private static float[] EulerMatrix(float rx, float ry, float rz, int order)
        {
            string seq = EulerOrderNames[order >= 0 && order < EulerOrderNames.Length ? order : 0];
            float[] mx = RotX(rx), my = RotY(ry), mz = RotZ(rz);
            float[] result = Identity();
            float[] tmp = new float[16];
            foreach (char ch in seq)
            {
                float[] m = ch == 'X' ? mx : (ch == 'Y' ? my : mz);
                Multiply(result, 0, m, 0, tmp, 0);
                Array.Copy(tmp, result, 16);
            }
            return result;
        }

        private static float[] Identity()
        {
            var m = new float[16];
            m[0] = m[5] = m[10] = m[15] = 1f;
            return m;
        }

        private static float[] RotX(float deg)
        {
            double a = deg * Math.PI / 180.0, c = Math.Cos(a), s = Math.Sin(a);
            float[] m = Identity();
            m[5] = (float)c; m[6] = (float)-s; m[9] = (float)s; m[10] = (float)c;
            return m;
        }

        private static float[] RotY(float deg)
        {
            double a = deg * Math.PI / 180.0, c = Math.Cos(a), s = Math.Sin(a);
            float[] m = Identity();
            m[0] = (float)c; m[2] = (float)s; m[8] = (float)-s; m[10] = (float)c;
            return m;
        }

        private static float[] RotZ(float deg)
        {
            double a = deg * Math.PI / 180.0, c = Math.Cos(a), s = Math.Sin(a);
            float[] m = Identity();
            m[0] = (float)c; m[1] = (float)-s; m[4] = (float)s; m[5] = (float)c;
            return m;
        }

        /// <summary>C = A * B（行主序、列向量约定）</summary>
        private static void Multiply(float[] a, int ao, float[] b, int bo, float[] dst, int dOffset)
        {
            float a00 = a[ao], a01 = a[ao + 1], a02 = a[ao + 2], a03 = a[ao + 3];
            float a10 = a[ao + 4], a11 = a[ao + 5], a12 = a[ao + 6], a13 = a[ao + 7];
            float a20 = a[ao + 8], a21 = a[ao + 9], a22 = a[ao + 10], a23 = a[ao + 11];
            float a30 = a[ao + 12], a31 = a[ao + 13], a32 = a[ao + 14], a33 = a[ao + 15];
            float b00 = b[bo], b01 = b[bo + 1], b02 = b[bo + 2], b03 = b[bo + 3];
            float b10 = b[bo + 4], b11 = b[bo + 5], b12 = b[bo + 6], b13 = b[bo + 7];
            float b20 = b[bo + 8], b21 = b[bo + 9], b22 = b[bo + 10], b23 = b[bo + 11];
            float b30 = b[bo + 12], b31 = b[bo + 13], b32 = b[bo + 14], b33 = b[bo + 15];
            dst[dOffset] = a00 * b00 + a01 * b10 + a02 * b20 + a03 * b30;
            dst[dOffset + 1] = a00 * b01 + a01 * b11 + a02 * b21 + a03 * b31;
            dst[dOffset + 2] = a00 * b02 + a01 * b12 + a02 * b22 + a03 * b32;
            dst[dOffset + 3] = a00 * b03 + a01 * b13 + a02 * b23 + a03 * b33;
            dst[dOffset + 4] = a10 * b00 + a11 * b10 + a12 * b20 + a13 * b30;
            dst[dOffset + 5] = a10 * b01 + a11 * b11 + a12 * b21 + a13 * b31;
            dst[dOffset + 6] = a10 * b02 + a11 * b12 + a12 * b22 + a13 * b32;
            dst[dOffset + 7] = a10 * b03 + a11 * b13 + a12 * b23 + a13 * b33;
            dst[dOffset + 8] = a20 * b00 + a21 * b10 + a22 * b20 + a23 * b30;
            dst[dOffset + 9] = a20 * b01 + a21 * b11 + a22 * b21 + a23 * b31;
            dst[dOffset + 10] = a20 * b02 + a21 * b12 + a22 * b22 + a23 * b32;
            dst[dOffset + 11] = a20 * b03 + a21 * b13 + a22 * b23 + a23 * b33;
            dst[dOffset + 12] = a30 * b00 + a31 * b10 + a32 * b20 + a33 * b30;
            dst[dOffset + 13] = a30 * b01 + a31 * b11 + a32 * b21 + a33 * b31;
            dst[dOffset + 14] = a30 * b02 + a31 * b12 + a32 * b22 + a33 * b32;
            dst[dOffset + 15] = a30 * b03 + a31 * b13 + a32 * b23 + a33 * b33;
        }

        /// <summary>4x4 求逆，失败时输出单位矩阵</summary>
        private static void Invert(float[] m, int o, float[] dst, int d)
        {
            double a00 = m[o], a01 = m[o + 1], a02 = m[o + 2], a03 = m[o + 3];
            double a10 = m[o + 4], a11 = m[o + 5], a12 = m[o + 6], a13 = m[o + 7];
            double a20 = m[o + 8], a21 = m[o + 9], a22 = m[o + 10], a23 = m[o + 11];
            double a30 = m[o + 12], a31 = m[o + 13], a32 = m[o + 14], a33 = m[o + 15];
            double b00 = a00 * a11 - a01 * a10, b01 = a00 * a12 - a02 * a10;
            double b02 = a00 * a13 - a03 * a10, b03 = a01 * a12 - a02 * a11;
            double b04 = a01 * a13 - a03 * a11, b05 = a02 * a13 - a03 * a12;
            double b06 = a20 * a31 - a21 * a30, b07 = a20 * a32 - a22 * a30;
            double b08 = a20 * a33 - a23 * a30, b09 = a21 * a32 - a22 * a31;
            double b10 = a21 * a33 - a23 * a31, b11 = a22 * a33 - a23 * a32;
            double det = b00 * b11 - b01 * b10 + b02 * b09 + b03 * b08 - b04 * b07 + b05 * b06;
            if (Math.Abs(det) < 1e-12)
            {
                float[] id = Identity();
                Array.Copy(id, 0, dst, d, 16);
                return;
            }
            double inv = 1.0 / det;
            dst[d] = (float)((a11 * b11 - a12 * b10 + a13 * b09) * inv);
            dst[d + 1] = (float)((a02 * b10 - a01 * b11 - a03 * b09) * inv);
            dst[d + 2] = (float)((a31 * b05 - a32 * b04 + a33 * b03) * inv);
            dst[d + 3] = (float)((a22 * b04 - a21 * b05 - a23 * b03) * inv);
            dst[d + 4] = (float)((a12 * b08 - a10 * b11 - a13 * b07) * inv);
            dst[d + 5] = (float)((a00 * b11 - a02 * b08 + a03 * b07) * inv);
            dst[d + 6] = (float)((a32 * b02 - a30 * b05 - a33 * b01) * inv);
            dst[d + 7] = (float)((a20 * b05 - a22 * b02 + a23 * b01) * inv);
            dst[d + 8] = (float)((a10 * b10 - a11 * b08 + a13 * b06) * inv);
            dst[d + 9] = (float)((a01 * b08 - a00 * b10 - a03 * b06) * inv);
            dst[d + 10] = (float)((a30 * b04 - a31 * b02 + a33 * b00) * inv);
            dst[d + 11] = (float)((a21 * b02 - a20 * b04 - a23 * b00) * inv);
            dst[d + 12] = (float)((a11 * b07 - a10 * b09 - a12 * b06) * inv);
            dst[d + 13] = (float)((a00 * b09 - a01 * b07 + a02 * b06) * inv);
            dst[d + 14] = (float)((a31 * b01 - a30 * b03 - a32 * b00) * inv);
            dst[d + 15] = (float)((a20 * b03 - a21 * b01 + a22 * b00) * inv);
        }

        private static void AddInfluence(int[] bones, float[] weights, int vertex, int bone, float weight)
        {
            if (weight <= 0f) return;
            int baseOffset = vertex * 4;
            int free = -1, minSlot = 0;
            float minWeight = float.MaxValue;
            for (int s = 0; s < 4; s++)
            {
                if (bones[baseOffset + s] == bone)
                {
                    weights[baseOffset + s] += weight;
                    return;
                }
                if (bones[baseOffset + s] < 0 && free < 0) free = s;
                if (weights[baseOffset + s] < minWeight) { minWeight = weights[baseOffset + s]; minSlot = s; }
            }
            int slot = free >= 0 ? free : minSlot;
            bones[baseOffset + slot] = bone;
            weights[baseOffset + slot] = weight;
        }

        private static void NormalizeInfluences(int[] bones, float[] weights, int vertexCount)
        {
            for (int v = 0; v < vertexCount; v++)
            {
                float sum = 0f;
                for (int s = 0; s < 4; s++)
                {
                    int b = bones[v * 4 + s];
                    if (b < 0) { weights[v * 4 + s] = 0f; continue; }
                    sum += weights[v * 4 + s];
                }
                if (sum > 1e-6f)
                    for (int s = 0; s < 4; s++) weights[v * 4 + s] /= sum;
            }
        }

        private static void NormalizeOffsets(ImportResult result, SkinInfo skin)
        {
            // 归一化参数在 BuildMesh 里以 minY 作为 Y 偏移重新算一遍，避免侵入原有返回值
            float[] raw = result.RawVertices;
            float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
            float maxX = float.MinValue, maxZ = float.MinValue;
            for (int i = 0; i + 2 < raw.Length; i += 3)
            {
                if (raw[i] < minX) minX = raw[i];
                if (raw[i] > maxX) maxX = raw[i];
                if (raw[i + 1] < minY) minY = raw[i + 1];
                if (raw[i + 2] < minZ) minZ = raw[i + 2];
                if (raw[i + 2] > maxZ) maxZ = raw[i + 2];
            }
            skin.OffsetX = (minX + maxX) * 0.5f;
            skin.OffsetY = minY;
            skin.OffsetZ = (minZ + maxZ) * 0.5f;
        }

        /// <summary>旧版 Takes → Take → Model → Channel(Transform) → Channel(T/R/S) → Channel(X/Y/Z) → Key 关键帧</summary>
        private static void BuildSkeletalAnimations(FbxNodeModel root, ImportResult result)
        {
            SkinInfo skin = result.Skin;
            if (skin == null) return;
            FbxNodeModel takes = FindChild(root, "Takes");
            if (takes == null) return;

            var clips = new List<SkeletalClipInfo>();
            foreach (FbxNodeModel take in takes.Children)
            {
                if (!string.Equals(take.Name, "Take", StringComparison.OrdinalIgnoreCase)) continue;
                var tracks = new BoneTrackInfo[skin.BoneCount];
                float length = 0f;
                float keyEnd = 0f;

                double[] localTime = ReadArray(FindChild(take, "LocalTime"));
                if (localTime != null && localTime.Length >= 2)
                    length = (float)((localTime[1] - localTime[0]) / FbxTicksPerSecond);

                foreach (FbxNodeModel model in take.Children)
                {
                    if (!string.Equals(model.Name, "Model", StringComparison.OrdinalIgnoreCase)) continue;
                    string boneName = LegacyObjectName(model);
                    if (string.IsNullOrEmpty(boneName)) boneName = ReadObjectName(model);
                    int bi = Array.FindIndex(skin.BoneNames, x => string.Equals(x, boneName, StringComparison.Ordinal));
                    if (bi < 0) continue;

                    var track = new BoneTrackInfo();
                    FbxNodeModel transform = FindChild(model, "Channel");
                    if (transform != null)
                    {
                        foreach (FbxNodeModel channel in transform.Children)
                        {
                            if (!string.Equals(channel.Name, "Channel", StringComparison.OrdinalIgnoreCase)) continue;
                            string prop = channel.Props.Count > 0 ? channel.Props[0] as string : null;
                            if (string.IsNullOrEmpty(prop)) continue;
                            var axes = new AnimationCurveInfo[3];
                            float axisEnd;
                            foreach (FbxNodeModel axisChannel in channel.Children)
                            {
                                if (!string.Equals(axisChannel.Name, "Channel", StringComparison.OrdinalIgnoreCase)) continue;
                                string axisName = axisChannel.Props.Count > 0 ? axisChannel.Props[0] as string : null;
                                int axis = AxisIndex(axisName);
                                if (axis < 0) continue;
                                axes[axis] = ParseLegacyKeyChannel(axisChannel, out axisEnd);
                                if (axisEnd > keyEnd) keyEnd = axisEnd;
                            }
                            if (string.Equals(prop, "T", StringComparison.OrdinalIgnoreCase))
                            { track.TX = axes[0]; track.TY = axes[1]; track.TZ = axes[2]; }
                            else if (string.Equals(prop, "R", StringComparison.OrdinalIgnoreCase))
                            { track.RX = axes[0]; track.RY = axes[1]; track.RZ = axes[2]; }
                            else if (string.Equals(prop, "S", StringComparison.OrdinalIgnoreCase))
                            { track.SX = axes[0]; track.SY = axes[1]; track.SZ = axes[2]; }
                        }
                    }
                    if (track.HasAny) tracks[bi] = track;
                }

                bool any = false;
                foreach (BoneTrackInfo t in tracks) if (t != null) { any = true; break; }
                if (!any) continue;

                string name = ReadObjectName(take);
                if (string.IsNullOrEmpty(name)) name = "Take " + (clips.Count + 1);
                clips.Add(new SkeletalClipInfo
                {
                    Name = name,
                    // 旧版导出器常把 Take 的 LocalTime 写得比最后一个关键帧更长（末尾一段静止），
                    // 循环时会表现为每圈停顿一下，因此以关键帧末尾为准。
                    Length = keyEnd > 0.01f ? keyEnd : (length > 0.01f ? length : 1f),
                    Bones = tracks
                });
            }
            if (clips.Count > 0) result.SkeletalAnimations = clips.ToArray();
        }

        private static int AxisIndex(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length != 1) return -1;
            switch (char.ToUpperInvariant(name[0]))
            {
                case 'X': return 0;
                case 'Y': return 1;
                case 'Z': return 2;
                default: return -1;
            }
        }

        /// <summary>旧版关键帧：Key 节点里每 5 个属性一组（时间 tick、值、3 个标记）</summary>
        private static AnimationCurveInfo ParseLegacyKeyChannel(FbxNodeModel channel, out float endTime)
        {
            endTime = 0f;
            var times = new List<float>();
            var values = new List<float>();
            foreach (FbxNodeModel key in channel.Children)
            {
                if (!string.Equals(key.Name, "Key", StringComparison.OrdinalIgnoreCase)) continue;
                int count = key.Props.Count / 5;
                for (int i = 0; i < count; i++)
                {
                    long ticks;
                    float value;
                    if (!TryPropLong(key.Props[i * 5], out ticks)) continue;
                    if (!TryPropFloat(key.Props[i * 5 + 1], out value)) continue;
                    float t = (float)(ticks / FbxTicksPerSecond);
                    times.Add(t);
                    values.Add(value);
                    if (t > endTime) endTime = t;
                }
            }
            if (times.Count == 0) return null;
            return new AnimationCurveInfo { Times = times.ToArray(), Values = values.ToArray() };
        }

        /// <summary>
        /// 逐顶点 CPU 蒙皮：按剪辑时间求每根骨骼的世界矩阵，乘绑定逆矩阵后混合 4 个权重，
        /// 输出已归一化（居中 / 贴地 / 缩放）的顶点位置与法线。
        /// </summary>
        public static void EvaluateSkin(ImportResult result, SkeletalClipInfo clip, float time,
            float[] outPositions, float[] outNormals)
        {
            SkinInfo skin = result.Skin;
            if (skin == null || outPositions == null) return;
            int boneCount = skin.BoneCount;
            int vertexCount = skin.VertexCount;

            var local = new float[boneCount * 16];
            var world = new float[boneCount * 16];
            var skinMat = new float[boneCount * 16];
            var normalMat = new float[boneCount * 9];

            float[] tSrc = (float[])skin.RestT.Clone();
            float[] rSrc = (float[])skin.RestR.Clone();
            float[] sSrc = (float[])skin.RestS.Clone();
            if (clip != null && clip.Bones != null)
            {
                int n = Math.Min(boneCount, clip.Bones.Length);
                for (int i = 0; i < n; i++)
                {
                    BoneTrackInfo tr = clip.Bones[i];
                    if (tr == null) continue;
                    if (tr.TX != null) tSrc[i * 3] = tr.TX.Evaluate(time);
                    if (tr.TY != null) tSrc[i * 3 + 1] = tr.TY.Evaluate(time);
                    if (tr.TZ != null) tSrc[i * 3 + 2] = tr.TZ.Evaluate(time);
                    if (tr.RX != null) rSrc[i * 3] = tr.RX.Evaluate(time);
                    if (tr.RY != null) rSrc[i * 3 + 1] = tr.RY.Evaluate(time);
                    if (tr.RZ != null) rSrc[i * 3 + 2] = tr.RZ.Evaluate(time);
                    if (tr.SX != null) sSrc[i * 3] = tr.SX.Evaluate(time);
                    if (tr.SY != null) sSrc[i * 3 + 1] = tr.SY.Evaluate(time);
                    if (tr.SZ != null) sSrc[i * 3 + 2] = tr.SZ.Evaluate(time);
                }
            }

            for (int i = 0; i < boneCount; i++)
            {
                ComposeLocal(tSrc, rSrc, sSrc, skin.PreRotation, skin.RotationOrder[i], i, local);
                int parent = skin.BoneParents[i];
                if (parent >= 0) Multiply(world, parent * 16, local, i * 16, world, i * 16);
                else Array.Copy(local, i * 16, world, i * 16, 16);
                Multiply(world, i * 16, skin.InverseBind, i * 16, skinMat, i * 16);
                // Z-up 场景：把蒙皮矩阵共轭到 Y-up（顶点在导入时已转过）
                if (skin.UpAxis == 2) ConjugateZUp(skinMat, i * 16);
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                        normalMat[(i * 3 + r) * 3 + c] = skinMat[i * 16 + r * 4 + c];
            }

            float[] raw = skin.RestVertices;
            float[] restNormals = result.Normals;
            float scale = skin.NormalizeScale;
            float offX = skin.OffsetX, offY = skin.OffsetY, offZ = skin.OffsetZ;
            int[] vb = skin.VertexBones;
            float[] vw = skin.VertexWeights;

            for (int v = 0; v < vertexCount; v++)
            {
                float x = raw[v * 3], y = raw[v * 3 + 1], z = raw[v * 3 + 2];
                float px = 0f, py = 0f, pz = 0f;
                float nx = 0f, ny = 0f, nz = 0f;
                bool hasNormal = restNormals != null && restNormals.Length >= (v + 1) * 3;
                float rx = hasNormal ? restNormals[v * 3] : 0f;
                float ry = hasNormal ? restNormals[v * 3 + 1] : 0f;
                float rz = hasNormal ? restNormals[v * 3 + 2] : 0f;
                float sum = 0f;
                for (int s = 0; s < 4; s++)
                {
                    int bi = vb[v * 4 + s];
                    if (bi < 0) continue;
                    float w = vw[v * 4 + s];
                    if (w <= 0f) continue;
                    int m = bi * 16;
                    px += w * (skinMat[m] * x + skinMat[m + 1] * y + skinMat[m + 2] * z + skinMat[m + 3]);
                    py += w * (skinMat[m + 4] * x + skinMat[m + 5] * y + skinMat[m + 6] * z + skinMat[m + 7]);
                    pz += w * (skinMat[m + 8] * x + skinMat[m + 9] * y + skinMat[m + 10] * z + skinMat[m + 11]);
                    if (outNormals != null && hasNormal)
                    {
                        int nm = bi * 9;
                        nx += w * (normalMat[nm] * rx + normalMat[nm + 1] * ry + normalMat[nm + 2] * rz);
                        ny += w * (normalMat[nm + 3] * rx + normalMat[nm + 4] * ry + normalMat[nm + 5] * rz);
                        nz += w * (normalMat[nm + 6] * rx + normalMat[nm + 7] * ry + normalMat[nm + 8] * rz);
                    }
                    sum += w;
                }
                if (sum < 1e-6f)
                {
                    px = x; py = y; pz = z;
                    nx = rx; ny = ry; nz = rz;
                }
                outPositions[v * 3] = (px - offX) * scale;
                outPositions[v * 3 + 1] = (py - offY) * scale;
                outPositions[v * 3 + 2] = (pz - offZ) * scale;
                if (outNormals != null && v * 3 + 2 < outNormals.Length)
                {
                    float len = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                    if (len > 1e-8f) { nx /= len; ny /= len; nz /= len; }
                    outNormals[v * 3] = nx;
                    outNormals[v * 3 + 1] = ny;
                    outNormals[v * 3 + 2] = nz;
                }
            }
        }

        /// <summary>M' = C * M * C⁻¹，C 为 Z-up → Y-up 的旋转（(x,y,z) → (x,z,-y)）</summary>
        private static void ConjugateZUp(float[] m, int offset)
        {
            float[] tmp = new float[16];
            float[] c = Identity(), ci = Identity();
            c[5] = 0; c[6] = 1; c[9] = -1; c[10] = 0;
            ci[5] = 0; ci[6] = -1; ci[9] = 1; ci[10] = 0;
            Multiply(c, 0, m, offset, tmp, 0);
            Multiply(tmp, 0, ci, 0, m, offset);
        }

        // ==================== 二进制 FBX ====================

        private static FbxNodeModel ParseBinary(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var br = new BinaryReader(ms))
            {
                br.ReadBytes(21);          // "Kaydara FBX Binary  \0"
                br.ReadBytes(2);           // 0x1A 0x00
                int version = br.ReadInt32();
                if (version < 6000 || version > 8000)
                    throw new InvalidDataException("不支持的 FBX 版本号 " + version);

                bool wide = version >= 7500;
                var root = new FbxNodeModel();
                while (ms.Position < ms.Length)
                {
                    FbxNodeModel node = ReadBinaryNode(br, wide, ms.Length);
                    if (node == null) break;
                    root.Children.Add(node);
                }
                return root;
            }
        }

        private static FbxNodeModel ReadBinaryNode(BinaryReader br, bool wide, long fileLength)
        {
            long recordHead = wide ? 25 : 13;
            if (br.BaseStream.Position + recordHead > fileLength) return null;

            long endOffset = wide ? br.ReadInt64() : br.ReadUInt32();
            long numProps = wide ? br.ReadInt64() : br.ReadUInt32();
            if (wide) br.ReadInt64(); else br.ReadUInt32();   // PropertyListLen 不需要
            int nameLen = br.ReadByte();
            if (endOffset == 0) return null;

            string name = nameLen > 0
                ? Encoding.UTF8.GetString(br.ReadBytes(nameLen))
                : "";
            int nul = name.IndexOf('\0');
            if (nul >= 0) name = name.Substring(0, nul);

            var node = new FbxNodeModel { Name = name };
            for (long i = 0; i < numProps; i++)
                node.Props.Add(ReadBinaryProperty(br));

            while (br.BaseStream.Position < endOffset && br.BaseStream.Position < fileLength)
            {
                FbxNodeModel child = ReadBinaryNode(br, wide, fileLength);
                if (child == null) break;
                node.Children.Add(child);
            }
            if (endOffset > 0 && endOffset <= fileLength) br.BaseStream.Position = endOffset;
            return node;
        }

        private static object ReadBinaryProperty(BinaryReader br)
        {
            char type = (char)br.ReadByte();
            switch (type)
            {
                case 'Y': return br.ReadInt16();
                case 'C': return br.ReadByte() != 0;
                case 'I': return br.ReadInt32();
                case 'F': return br.ReadSingle();
                case 'D': return br.ReadDouble();
                case 'L': return br.ReadInt64();
                case 'S':
                case 'R':
                {
                    int len = (int)br.ReadUInt32();
                    byte[] raw = br.ReadBytes(len);
                    return type == 'S' ? (object)Encoding.UTF8.GetString(raw) : raw;
                }
                case 'f':
                case 'd':
                case 'l':
                case 'i':
                case 'b':
                {
                    int count = (int)br.ReadUInt32();
                    int encoding = (int)br.ReadUInt32();
                    int compressedLen = (int)br.ReadUInt32();
                    byte[] raw;
                    if (encoding == 1)
                    {
                        byte[] packed = br.ReadBytes(compressedLen);
                        raw = InflateZlib(packed);
                    }
                    else
                    {
                        raw = br.ReadBytes(compressedLen > 0 ? compressedLen : count * BinaryElementSize(type));
                    }
                    return ConvertArray(type, count, raw);
                }
                default:
                    throw new InvalidDataException("未知的 FBX 属性类型 '" + type + "'");
            }
        }

        private static int BinaryElementSize(char type)
        {
            switch (type)
            {
                case 'f': case 'i': return 4;
                case 'd': case 'l': return 8;
                default: return 1;
            }
        }

        private static object ConvertArray(char type, int count, byte[] raw)
        {
            int size = BinaryElementSize(type);
            if (raw == null) raw = new byte[0];
            int usable = Math.Min(count, raw.Length / Math.Max(1, size));
            switch (type)
            {
                case 'f':
                {
                    var a = new float[usable];
                    for (int i = 0; i < usable; i++) a[i] = BitConverter.ToSingle(raw, i * 4);
                    return a;
                }
                case 'i':
                {
                    var a = new int[usable];
                    for (int i = 0; i < usable; i++) a[i] = BitConverter.ToInt32(raw, i * 4);
                    return a;
                }
                case 'd':
                {
                    var a = new double[usable];
                    for (int i = 0; i < usable; i++) a[i] = BitConverter.ToDouble(raw, i * 8);
                    return a;
                }
                case 'l':
                {
                    var a = new long[usable];
                    for (int i = 0; i < usable; i++) a[i] = BitConverter.ToInt64(raw, i * 8);
                    return a;
                }
                default:
                {
                    var a = new byte[usable];
                    Array.Copy(raw, a, usable);
                    return a;
                }
            }
        }

        private static byte[] InflateZlib(byte[] z)
        {
            if (z == null || z.Length < 3) return new byte[0];
            using (var ms = new MemoryStream(z, 2, z.Length - 2))
            using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
            using (var outMs = new MemoryStream())
            {
                ds.CopyTo(outMs);
                return outMs.ToArray();
            }
        }

        // ==================== ASCII FBX ====================

        private static FbxNodeModel ParseAscii(byte[] data)
        {
            string text = DecodeText(data);
            if (text.IndexOf("FBX", StringComparison.OrdinalIgnoreCase) < 0
                || (text.IndexOf("Objects", StringComparison.OrdinalIgnoreCase) < 0
                    && text.IndexOf("Geometry", StringComparison.OrdinalIgnoreCase) < 0))
                return null;

            List<string> tokens = TokenizeAscii(text);
            int pos = 0;
            var root = new FbxNodeModel();
            while (pos < tokens.Count)
            {
                while (pos < tokens.Count && tokens[pos] == "\n") pos++;
                if (pos >= tokens.Count) break;
                FbxNodeModel node = ParseAsciiNode(tokens, ref pos);
                if (node == null)
                {
                    pos++;
                    continue;
                }
                root.Children.Add(node);
            }
            return root;
        }

        private static string DecodeText(byte[] data)
        {
            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
                return Encoding.UTF8.GetString(data, 3, data.Length - 3);
            return Encoding.UTF8.GetString(data);
        }

        private static List<string> TokenizeAscii(string text)
        {
            var tokens = new List<string>();
            int i = 0, len = text.Length;
            while (i < len)
            {
                char c = text[i];
                if (c == ';')
                {
                    while (i < len && text[i] != '\n') i++;
                    continue;
                }
                if (c == '\r') { i++; continue; }
                if (c == '\n') { tokens.Add("\n"); i++; continue; }
                if (char.IsWhiteSpace(c) || c == ',') { i++; continue; }
                if (c == '{' || c == '}' || c == ':')
                {
                    tokens.Add(c.ToString());
                    i++;
                    continue;
                }
                if (c == '"')
                {
                    int j = i + 1;
                    var sb = new StringBuilder();
                    while (j < len && text[j] != '"')
                    {
                        sb.Append(text[j]);
                        j++;
                    }
                    tokens.Add(sb.ToString());
                    i = j + 1;
                    continue;
                }
                int start = i;
                while (i < len && !char.IsWhiteSpace(text[i]) && text[i] != ',' && text[i] != '{'
                       && text[i] != '}' && text[i] != ':' && text[i] != ';' && text[i] != '"')
                    i++;
                tokens.Add(text.Substring(start, i - start));
            }
            return tokens;
        }

        private static FbxNodeModel ParseAsciiNode(List<string> tokens, ref int pos)
        {
            while (pos < tokens.Count && tokens[pos] == "\n") pos++;
            if (pos >= tokens.Count) return null;

            string name = tokens[pos];
            if (name == "}" || name == "{" || name == ":") return null;
            pos++;
            while (pos < tokens.Count && tokens[pos] == "\n") pos++;
            if (pos >= tokens.Count || tokens[pos] != ":") return null;
            pos++;

            var node = new FbxNodeModel { Name = name };

            // 头部属性（数组标记 *N 忽略）；遇到 { 或换行结束
            while (pos < tokens.Count && tokens[pos] != "{" && tokens[pos] != "}")
            {
                string t = tokens[pos];
                if (t == "\n") { pos++; break; }
                pos++;
                if (t.StartsWith("*", StringComparison.Ordinal)) continue;
                node.Props.Add(ParseScalar(t));
            }

            bool isArray = string.Equals(name, "a", StringComparison.OrdinalIgnoreCase);
            if (isArray)
            {
                // ASCII 数组：数值可能跨多行，一直读到右花括号
                while (pos < tokens.Count && tokens[pos] != "}")
                {
                    string t = tokens[pos];
                    pos++;
                    if (t == "\n") continue;
                    node.Props.Add(ParseScalar(t));
                }
                return node;
            }

            if (pos < tokens.Count && tokens[pos] == "{")
            {
                pos++;
                while (pos < tokens.Count)
                {
                    while (pos < tokens.Count && tokens[pos] == "\n") pos++;
                    if (pos >= tokens.Count) break;
                    if (tokens[pos] == "}")
                    {
                        pos++;
                        break;
                    }
                    FbxNodeModel child = ParseAsciiNode(tokens, ref pos);
                    if (child == null)
                    {
                        pos++;
                        continue;
                    }
                    node.Children.Add(child);
                }
            }
            return node;
        }

        private static object ParseScalar(string token)
        {
            long l;
            if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out l)) return l;
            double d;
            if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return token;
        }
    }
}
