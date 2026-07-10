namespace TSN_code.Models
{
    /// <summary>
    /// cLocation.type 物理空间节点类型
    /// </summary>
    public static class LocationType
    {
        /// <summary>外锚地区域 (c^{outP})</summary>
        public const int OutPort = 0;
        /// <summary>航道离散点区域 (c^{way})</summary>
        public const int Channel = 1;
        /// <summary>内锚地区域 (c^{inP})</summary>
        public const int InPort = 2;
        /// <summary>泊位区域（含操纵水域、等待档位点、服务档位点）</summary>
        public const int Berth = 3;
    }

    /// <summary>
    /// cLocation.subIndex 中 berth 节点的 kind 编码
    /// subIndex = berthId * 1000 + kind * 100 + layerIndex
    /// </summary>
    public static class BerthNodeKind
    {
        /// <summary>操纵水域 c(b)^{area}</summary>
        public const int Area = 0;
        /// <summary>等待档位点 w_{b,i}（物理占用，不占岸桥）</summary>
        public const int Wait = 1;
        /// <summary>服务档位点 s_{b,i}（物理占用 + 岸桥占用）</summary>
        public const int Service = 2;
    }

    /// <summary>
    /// cArc.type 时空弧功能类型
    /// </summary>
    public static class ArcType
    {
        /// <summary>通航运行弧 (Sailing)</summary>
        public const int Sailing = 0;
        /// <summary>靠泊准备弧 (Ready In): area → 最外侧等待点</summary>
        public const int ReadyIn = 1;
        /// <summary>离泊准备弧 (Ready Out): 最外侧等待点 → area</summary>
        public const int ReadyOut = 2;
        /// <summary>档位物理切换弧 (Shifting): w_{b,i+1} ↔ w_{b,i}, Δt=1</summary>
        public const int Shifting = 3;
        /// <summary>开始作业弧 (Start Work): w_{b,i} → s_{b,i}, Δt=1</summary>
        public const int StartWork = 4;
        /// <summary>持续作业弧 (Working): s_{b,i} → s_{b,i}, Δt=1</summary>
        public const int Working = 5;
        /// <summary>作业结束转等待弧 (Finish Work): s_{b,i} → w_{b,i}, Δt=1</summary>
        public const int FinishWork = 6;
        /// <summary>原地等待弧 (Waiting): Δt=1</summary>
        public const int Waiting = 7;
        /// <summary>虚拟接入与离开弧 (Source & Sink)</summary>
        public const int SourceSink = 8;
    }

    /// <summary>
    /// cLocation 辅助构建与解码
    /// </summary>
    public static class LocationHelper
    {
        /// <summary>构造 berth 区域的 subIndex</summary>
        public static int MakeBerthSubIndex(int berthId, int kind, int layerIndex)
        {
            return berthId * 1000 + kind * 100 + layerIndex;
        }

        /// <summary>解码 berthId</summary>
        public static int DecodeBerthId(int subIndex) => subIndex / 1000;

        /// <summary>解码节点种类</summary>
        public static int DecodeKind(int subIndex) => (subIndex % 1000) / 100;

        /// <summary>解码档位号 (1-based, area=0)</summary>
        public static int DecodeLayerIndex(int subIndex) => subIndex % 100;

        /// <summary>是否为等待点</summary>
        public static bool IsWaitNode(int subIndex) => DecodeKind(subIndex) == BerthNodeKind.Wait;

        /// <summary>是否为服务点</summary>
        public static bool IsServiceNode(int subIndex) => DecodeKind(subIndex) == BerthNodeKind.Service;

        /// <summary>是否为操纵水域</summary>
        public static bool IsAreaNode(int subIndex) => DecodeKind(subIndex) == BerthNodeKind.Area;
    }
}