using System;
using System.Collections.Generic;
using System.Linq;

namespace TSN_code.Models
{
    /// <summary>
    /// 物理位置（对应文档 cLocation）
    /// </summary>
    public class cLocation
    {
        /// <summary>全局唯一ID</summary>
        public int uuid;
        /// <summary>
        /// 0-外锚地区域 OutPort
        /// 1-航道离散点区域 Channel
        /// 2-内锚地区域 InPort
        /// 3-泊位区域 Berth（含操纵水域、等待档位点、服务档位点）
        /// </summary>
        public int type;
        /// <summary>
        /// 子编号：
        /// - Channel: 从港外到港内从0开始编号
        /// - Berth: subIndex = berthId * 1000 + kind * 100 + layerIndex
        /// </summary>
        public int subIndex;

        public override string ToString() => $"Location[{uuid}](type={type}, sub={subIndex})";
    }

    /// <summary>
    /// 时空节点（对应文档 cVertex）
    /// </summary>
    public class cVertex
    {
        /// <summary>全局唯一ID</summary>
        public int uuid;
        /// <summary>所属船舶ID（-1表示非特定船舶）</summary>
        public int shipId = -1;
        /// <summary>时间步编号</summary>
        public int id_timeStep;
        /// <summary>物理位置编号（引用 cLocation.uuid）</summary>
        public int id_location;
        /// <summary>出弧ID列表</summary>
        public List<int> outArcs = new();
        /// <summary>入弧ID列表</summary>
        public List<int> inArcs = new();
        /// <summary>是否为虚拟源点 O_k</summary>
        public bool isSource;
        /// <summary>是否为虚拟汇点 D_k</summary>
        public bool isSink;

        public override string ToString()
        {
            if (isSource) return $"O_{shipId}";
            if (isSink) return $"D_{shipId}";
            return $"v[{uuid}](loc={id_location}, t={id_timeStep}, k={shipId})";
        }
    }

    /// <summary>
    /// 时空有向弧（对应文档 cArc）
    /// </summary>
    public class cArc
    {
        /// <summary>全局唯一ID</summary>
        public int uuid;
        /// <summary>弧尾节点引用</summary>
        public cVertex inVertex;
        /// <summary>弧头节点引用</summary>
        public cVertex outVertex;
        /// <summary>弧类型：0-Sailing, 1-ReadyIn, 2-ReadyOut, 3-Shifting, 4-StartWork, 5-Working, 6-FinishWork, 7-Waiting, 8-SourceSink</summary>
        public int type;
        /// <summary>原始成本（时间长度）</summary>
        public double cost_orig;
        /// <summary>对偶成本（暂不用）</summary>
        public double cost_dual;
        /// <summary>关联泊位ID（-1 表示不关联）</summary>
        public int berthId = -1;
        /// <summary>关联档位号（-1 表示不关联，area=0, layer 1-based）</summary>
        public int layer = -1;

        public override string ToString() =>
            $"[Arc{uuid}]({inVertex?.uuid}→{outVertex?.uuid}, type={type}, cost={cost_orig}, b={berthId}, i={layer})";
    }

    /// <summary>
    /// 单艘船舶的时空网络（对应用户文档中描述的 cNetwork，但按船独立存储）
    /// </summary>
    public class cNetwork
    {
        /// <summary>所属船舶</summary>
        public cVessel vessel;
        /// <summary>所有时空节点</summary>
        public List<cVertex> m_vertices = new();
        /// <summary>所有时空弧</summary>
        public List<cArc> m_arcs = new();
        /// <summary>节点UUID到对象的映射</summary>
        public Dictionary<int, cVertex> vertexMap = new();
        /// <summary>弧UUID到对象的映射</summary>
        public Dictionary<int, cArc> arcMap = new();
        /// <summary>二维索引 [时间步][location uuid] → cVertex 对象引用</summary>
        public cVertex[][] vertex_time_loc; // [t][locId] -> cVertex, 其中 locId 是 location.uuid

        /// <summary>虚拟源点 O_k</summary>
        public cVertex sourceVertex;
        /// <summary>虚拟汇点 D_k</summary>
        public cVertex sinkVertex;
        /// <summary>源点UUID（便捷）</summary>
        public int sourceId => sourceVertex?.uuid ?? -1;
        /// <summary>汇点UUID（便捷）</summary>
        public int sinkId => sinkVertex?.uuid ?? -1;

        /// <summary>
        /// 根据 (location, time) 查找或创建时空节点（由 getDiscreteVertex 使用）
        /// </summary>
        public cVertex GetVertex(int locId, int timeStep)
        {
            if (timeStep >= 1 && timeStep < vertex_time_loc.Length &&
                locId < vertex_time_loc[timeStep].Length &&
                vertex_time_loc[timeStep][locId] != null)
            {
                return vertex_time_loc[timeStep][locId];
            }
            return null;
        }

        /// <summary>
        /// 注册节点到二维索引（由 getDiscreteVertex 使用）
        /// </summary>
        public void RegisterVertex(cVertex v)
        {
            if (!v.isSource && !v.isSink)
            {
                int t = v.id_timeStep;
                int loc = v.id_location;
                if (t < vertex_time_loc.Length && loc < vertex_time_loc[t].Length)
                    vertex_time_loc[t][loc] = v;
            }
        }
    }

    /// <summary>
    /// 完整离散化后的实例（所有船舶的 cNetwork 集合 + 公共 cLocation 列表）
    /// </summary>
    public class DiscreteInstance
    {
        /// <summary>时间域长度 T</summary>
        public int timeHorizon;
        /// <summary>所有物理位置</summary>
        public List<cLocation> locations = new();
        /// <summary>location uuid → cLocation 映射</summary>
        public Dictionary<int, cLocation> locationMap = new();
        /// <summary>每艘船舶的时空网络（shipId → cNetwork）</summary>
        public Dictionary<int, cNetwork> shipNetworks = new();
        /// <summary>码头输入数据引用</summary>
        public cTerminal terminal;

        // 便捷查询：按类型和subIndex查location
        public Dictionary<(int type, int subIndex), cLocation> locByTypeSub = new();
        /// <summary>港外交叉口 location</summary>
        public cLocation outPortLoc;
        /// <summary>内锚地 location</summary>
        public cLocation inPortLoc;
        /// <summary>航道离散点 locations（按 subIndex 0..way_length-1 排序）</summary>
        public List<cLocation> channelLocs = new();
        /// <summary>每个泊位的 locations：area / wait_i / service_i</summary>
        public List<BerthLocationGroup> berthGroups = new();

        /// <summary>根据 (type, subIndex) 获取 location uuid</summary>
        public int GetLocId(int type, int subIndex)
        {
            return locByTypeSub.TryGetValue((type, subIndex), out var loc) ? loc.uuid : -1;
        }
    }

    /// <summary>
    /// 泊位位置组：该泊位所有的 cLocation
    /// </summary>
    public class BerthLocationGroup
    {
        public int berthId;
        public int numLayers; // N_b^{inner}
        /// <summary>操纵水域 location</summary>
        public cLocation areaLoc;
        /// <summary>各档位等待点 locations（layer 1..N, 1=最内侧）</summary>
        public List<cLocation> waitLocs = new();
        /// <summary>各档位服务点 locations（layer 1..N, 1=最内侧）</summary>
        public List<cLocation> serviceLocs = new();

        /// <summary>最外侧等待点（靠离泊连接点）</summary>
        public cLocation outerWaitLoc => waitLocs.Count > 0 ? waitLocs[waitLocs.Count - 1] : null;
        /// <summary>最内侧等待点</summary>
        public cLocation innerWaitLoc => waitLocs.Count > 0 ? waitLocs[0] : null;
    }

    /// <summary>
    /// 求解结果（基于新数据结构）
    /// </summary>
    public class SolveResult
    {
        public double objectiveValue;
        public bool isFeasible;
        public double solverTime;
        public int mipGap;
        /// <summary>每艘船每条弧的取值：shipId → arcUuid → value</summary>
        public Dictionary<int, Dictionary<int, double>> arcFlow = new();
        /// <summary>每艘船选中的弧列表</summary>
        public Dictionary<int, List<cArc>> shipTrajectories = new();

        public void PrintSummary()
        {
            Console.WriteLine($"=== 求解结果 ===");
            Console.WriteLine($"目标值: {objectiveValue}");
            Console.WriteLine($"可行: {isFeasible}");
            Console.WriteLine($"MIP Gap: {mipGap}");
            Console.WriteLine($"求解时间: {solverTime:F2}s");
            Console.WriteLine($"船舶轨迹数: {shipTrajectories.Count}");
        }
    }
}