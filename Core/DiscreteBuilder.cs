using System;
using System.Collections.Generic;
using TSN_code.Models;

namespace TSN_code.Core
{
    //******************************************************************
    /// <summary>
    /// 离散化构建器：cTerminal → DiscreteInstance (cLocation + 每船cNetwork)
    /// 含 getDiscreteVertex() 和 getDiscreteArcs() 方法
    /// </summary>
    public class DiscreteBuilder
    {
        private readonly cTerminal _terminal;
        private readonly int _timeHorizon;
        private int _nextLocUuid;
        private int _nextVertUuid;
        private int _nextArcUuid;//

        public DiscreteBuilder(cTerminal terminal, int timeHorizon)
        {
            _terminal = terminal;
            _timeHorizon = timeHorizon;
            _nextLocUuid = 0;
            _nextVertUuid = 0;
            _nextArcUuid = 0;
        }

        /// <summary>
        /// 执行完整离散化
        /// </summary>
        public DiscreteInstance Build()
        {
            var inst = new DiscreteInstance
            {
                terminal = _terminal,
                timeHorizon = _timeHorizon
            };

            // 1. 创建所有 cLocation
            BuildLocations(inst);

            // 2. 为每艘船构建 cNetwork（含 getDiscreteVertex + getDiscreteArcs）
            foreach (var vessel in _terminal.m_Vessels)
            {
                var net = new cNetwork { vessel = vessel };
                GetDiscreteVertex(net, inst);
                GetDiscreteArcs(net, inst);
                inst.shipNetworks[vessel.id] = net;
            }

            return inst;
        }

        #region 构建 cLocation

        private void BuildLocations(DiscreteInstance inst)
        {
            // --- 外锚地 (type=0, subIndex=0) ---
            var outPort = AddLocation(inst, LocationType.OutPort, 0);
            inst.outPortLoc = outPort;

            // --- 航道离散点 (type=1, subIndex=0..way_length-1) ---
            for (int i = 0; i < _terminal.way_length; i++)
            {
                var ch = AddLocation(inst, LocationType.Channel, i);
                inst.channelLocs.Add(ch);
            }

            // --- 内锚地 (type=2, subIndex=0) ---
            var inPort = AddLocation(inst, LocationType.InPort, 0);
            inst.inPortLoc = inPort;

            // --- 泊位区域 (type=3) ---
            for (int bId = 0; bId < _terminal.BerthCount; bId++)
            {
                var group = new BerthLocationGroup
                {
                    berthId = bId,
                    numLayers = _terminal.berth_gearCap[bId]
                };

                // 操纵水域 area (kind=0, layerIndex=0)
                int areaSub = LocationHelper.MakeBerthSubIndex(bId, BerthNodeKind.Area, 0);
                var areaLoc = AddLocation(inst, LocationType.Berth, areaSub);
                group.areaLoc = areaLoc;

                // 每个档位：等待点 + 服务点
                for (int layer = 1; layer <= group.numLayers; layer++)
                {
                    // 等待点 w_{b,i} (kind=1)
                    int wSub = LocationHelper.MakeBerthSubIndex(bId, BerthNodeKind.Wait, layer);
                    var wLoc = AddLocation(inst, LocationType.Berth, wSub);
                    group.waitLocs.Add(wLoc);

                    // 服务点 s_{b,i} (kind=2)
                    int sSub = LocationHelper.MakeBerthSubIndex(bId, BerthNodeKind.Service, layer);
                    var sLoc = AddLocation(inst, LocationType.Berth, sSub);
                    group.serviceLocs.Add(sLoc);
                }

                inst.berthGroups.Add(group);
            }
        }

        private cLocation AddLocation(DiscreteInstance inst, int type, int subIndex)
        {
            var loc = new cLocation { uuid = _nextLocUuid++, type = type, subIndex = subIndex };
            inst.locations.Add(loc);
            inst.locationMap[loc.uuid] = loc;
            inst.locByTypeSub[(type, subIndex)] = loc;
            return loc;
        }

        #endregion

        #region getDiscreteVertex（按文档方法名）

        /// <summary>
        /// 创建时空节点：为每个 (location, time) 创建 cVertex，并建立二维索引 vertex_time_loc
        /// </summary>
        public void GetDiscreteVertex(cNetwork net, DiscreteInstance inst)
        {
            int T = _timeHorizon;
            var vessel = net.vessel;

            // 初始化二维索引：[T+1][maxLocUuid+1]
            int maxLocUuid = inst.locations.Count;
            net.vertex_time_loc = new cVertex[T + 1][];
            for (int t = 0; t <= T; t++)
                net.vertex_time_loc[t] = new cVertex[maxLocUuid];

            // 为每个 location × time 创建节点
            foreach (var loc in inst.locations)
            {
                for (int t = 1; t <= T; t++)
                {
                    var v = new cVertex
                    {
                        uuid = _nextVertUuid++,
                        shipId = vessel.id,
                        id_timeStep = t,
                        id_location = loc.uuid
                    };
                    net.m_vertices.Add(v);
                    net.vertexMap[v.uuid] = v;
                    net.vertex_time_loc[t][loc.uuid] = v;
                }
            }

            // 虚拟源点 O_k
            net.sourceVertex = new cVertex
            {
                uuid = _nextVertUuid++,
                shipId = vessel.id,
                isSource = true,
                id_timeStep = 0,
                id_location = -1
            };
            net.m_vertices.Add(net.sourceVertex);
            net.vertexMap[net.sourceVertex.uuid] = net.sourceVertex;

            // 虚拟汇点 D_k
            net.sinkVertex = new cVertex
            {
                uuid = _nextVertUuid++,
                shipId = vessel.id,
                isSink = true,
                id_timeStep = T + 1,
                id_location = -1
            };
            net.m_vertices.Add(net.sinkVertex);
            net.vertexMap[net.sinkVertex.uuid] = net.sinkVertex;
        }

        #endregion

        #region getDiscreteArcs（按文档方法名）

        /// <summary>
        /// 创建所有时空弧，并挂接到节点的 outArcs / inArcs 列表
        /// </summary>
        public void GetDiscreteArcs(cNetwork net, DiscreteInstance inst)
        {
            int T = _timeHorizon;
            var vessel = net.vessel;

            BuildSourceSinkArcs(net, inst, T);
            BuildSailingArcs(net, inst, T);
            BuildReadyArcs(net, inst, T);
            BuildShiftingArcs(net, inst, T);
            BuildBerthStateMachineArcs(net, inst, T);
            BuildOtherWaitingArcs(net, inst, T);
        }

        /// <summary>
        /// 源汇弧：O_k → c^{outP}(t≥arrival)，c^{outP}(t) → D_k
        /// </summary>
        private void BuildSourceSinkArcs(cNetwork net, DiscreteInstance inst, int T)
        {
            var vessel = net.vessel;
            int outPortId = inst.outPortLoc.uuid;

            // O_k → (outPort, t)  (t >= arrival)
            for (int t = vessel.time_outP; t <= T; t++)
            {
                var to = net.GetVertex(outPortId, t);
                if (to != null)
                    AddArc(net, ArcType.SourceSink, net.sourceVertex, to, 0);
            }

            // (outPort, t) → D_k
            for (int t = 1; t <= T; t++)
            {
                var from = net.GetVertex(outPortId, t);
                if (from != null)
                    AddArc(net, ArcType.SourceSink, from, net.sinkVertex, 0);
            }
        }

        /// <summary>
        /// 航行弧 (Sailing)：相邻航道截面间、港外↔航道、航道↔内锚地、内锚地↔各泊位水域
        /// </summary>
        private void BuildSailingArcs(cNetwork net, DiscreteInstance inst, int T)
        {
            int outPortId = inst.outPortLoc.uuid;
            int inPortId = inst.inPortLoc.uuid;
            var chLocs = inst.channelLocs;

            // 相邻航道元胞之间
            for (int i = 0; i < chLocs.Count - 1; i++)
            {
                int a = chLocs[i].uuid, b = chLocs[i + 1].uuid;
                for (int t = 1; t + 1 <= T; t++)
                {
                    var fa = net.GetVertex(a, t); var tb = net.GetVertex(b, t + 1);
                    if (fa != null && tb != null) AddArc(net, ArcType.Sailing, fa, tb, 1);
                    var fb = net.GetVertex(b, t); var ta = net.GetVertex(a, t + 1);
                    if (fb != null && ta != null) AddArc(net, ArcType.Sailing, fb, ta, 1);
                }
            }

            // 港外 ↔ 第一个航道元胞
            if (chLocs.Count > 0)
            {
                int fc = chLocs[0].uuid;
                for (int t = 1; t + 1 <= T; t++)
                {
                    var fo = net.GetVertex(outPortId, t); var tc = net.GetVertex(fc, t + 1);
                    if (fo != null && tc != null) AddArc(net, ArcType.Sailing, fo, tc, 1);
                    var ffc = net.GetVertex(fc, t); var to = net.GetVertex(outPortId, t + 1);
                    if (ffc != null && to != null) AddArc(net, ArcType.Sailing, ffc, to, 1);
                }
            }

            // 最后一个航道元胞 ↔ 内锚地
            if (chLocs.Count > 0)
            {
                int lc = chLocs[chLocs.Count - 1].uuid;
                for (int t = 1; t + 1 <= T; t++)
                {
                    var fl = net.GetVertex(lc, t); var ti = net.GetVertex(inPortId, t + 1);
                    if (fl != null && ti != null) AddArc(net, ArcType.Sailing, fl, ti, 1);
                    var fi = net.GetVertex(inPortId, t); var tl = net.GetVertex(lc, t + 1);
                    if (fi != null && tl != null) AddArc(net, ArcType.Sailing, fi, tl, 1);
                }
            }

            // 内锚地 ↔ 各泊位水域
            foreach (var grp in inst.berthGroups)
            {
                int areaId = grp.areaLoc.uuid;
                for (int t = 1; t + 1 <= T; t++)
                {
                    var fi = net.GetVertex(inPortId, t); var ta = net.GetVertex(areaId, t + 1);
                    if (fi != null && ta != null) AddArc(net, ArcType.Sailing, fi, ta, 1);
                    var fa = net.GetVertex(areaId, t); var ti = net.GetVertex(inPortId, t + 1);
                    if (fa != null && ti != null) AddArc(net, ArcType.Sailing, fa, ti, 1);
                }
            }
        }

        /// <summary>
        /// 靠离泊准备弧 (Ready In / Ready Out)
        /// area(t) → outerWait(t+ready) / outerWait(t) → area(t+ready)
        /// </summary>
        private void BuildReadyArcs(cNetwork net, DiscreteInstance inst, int T)
        {
            int ready = net.vessel.duration_ready;

            foreach (var grp in inst.berthGroups)
            {
                if (grp.outerWaitLoc == null) continue;
                int areaId = grp.areaLoc.uuid;
                int outerWId = grp.outerWaitLoc.uuid;

                // ReadyIn: area → outerWait
                for (int t = 1; t + ready <= T; t++)
                {
                    var from = net.GetVertex(areaId, t);
                    var to = net.GetVertex(outerWId, t + ready);
                    if (from != null && to != null)
                        AddArc(net, ArcType.ReadyIn, from, to, ready, grp.berthId);
                }

                // ReadyOut: outerWait → area
                for (int t = 1; t + ready <= T; t++)
                {
                    var from = net.GetVertex(outerWId, t);
                    var to = net.GetVertex(areaId, t + ready);
                    if (from != null && to != null)
                        AddArc(net, ArcType.ReadyOut, from, to, ready, grp.berthId);
                }
            }
        }

        /// <summary>
        /// 档位物理切换弧 (Shifting)：仅限等待点之间，Δt=1
        /// </summary>
        private void BuildShiftingArcs(cNetwork net, DiscreteInstance inst, int T)
        {
            foreach (var grp in inst.berthGroups)
            {
                for (int i = 0; i < grp.waitLocs.Count - 1; i++)
                {
                    int innerWId = grp.waitLocs[i].uuid;      // w_i
                    int outerWId = grp.waitLocs[i + 1].uuid;  // w_{i+1}

                    for (int t = 1; t + 1 <= T; t++)
                    {
                        // 向外：内→外 (w_i → w_{i+1})
                        var fi = net.GetVertex(innerWId, t);
                        var to = net.GetVertex(outerWId, t + 1);
                        if (fi != null && to != null)
                            AddArc(net, ArcType.Shifting, fi, to, 1, grp.berthId, i + 1);

                        // 向内：外→内 (w_{i+1} → w_i)
                        var fo = net.GetVertex(outerWId, t);
                        var ti = net.GetVertex(innerWId, t + 1);
                        if (fo != null && ti != null)
                            AddArc(net, ArcType.Shifting, fo, ti, 1, grp.berthId, i + 2);
                    }
                }
            }
        }

        /// <summary>
        /// 泊位档位内部状态机弧（全部 Δt=1）
        /// Waiting(w→w), StartWork(w→s), Working(s→s), FinishWork(s→w)
        /// </summary>
        private void BuildBerthStateMachineArcs(cNetwork net, DiscreteInstance inst, int T)
        {
            foreach (var grp in inst.berthGroups)
            {
                for (int i = 0; i < grp.waitLocs.Count; i++)
                {
                    int wId = grp.waitLocs[i].uuid;
                    int sId = grp.serviceLocs[i].uuid;
                    int layer = i + 1;

                    for (int t = 1; t + 1 <= T; t++)
                    {
                        var wFrom = net.GetVertex(wId, t);
                        var wTo = net.GetVertex(wId, t + 1);
                        var sFrom = net.GetVertex(sId, t);
                        var sTo = net.GetVertex(sId, t + 1);

                        // Waiting: w → w
                        if (wFrom != null && wTo != null)
                            AddArc(net, ArcType.Waiting, wFrom, wTo, 1, grp.berthId, layer);

                        // StartWork: w → s
                        if (wFrom != null && sTo != null)
                            AddArc(net, ArcType.StartWork, wFrom, sTo, 1, grp.berthId, layer);

                        // Working: s → s
                        if (sFrom != null && sTo != null)
                            AddArc(net, ArcType.Working, sFrom, sTo, 1, grp.berthId, layer);

                        // FinishWork: s → w
                        if (sFrom != null && wTo != null)
                            AddArc(net, ArcType.FinishWork, sFrom, wTo, 1, grp.berthId, layer);
                    }
                }
            }
        }

        /// <summary>
        /// 非泊位区域的等待弧（Δt=1）：OutPort, InPort, 各泊位水域
        /// </summary>
        private void BuildOtherWaitingArcs(cNetwork net, DiscreteInstance inst, int T)
        {
            // OutPort, InPort
            int[] nonBerthIds = { inst.outPortLoc.uuid, inst.inPortLoc.uuid };
            foreach (int locId in nonBerthIds)
            {
                for (int t = 1; t + 1 <= T; t++)
                {
                    var from = net.GetVertex(locId, t);
                    var to = net.GetVertex(locId, t + 1);
                    if (from != null && to != null)
                        AddArc(net, ArcType.Waiting, from, to, 1);
                }
            }

            // 各泊位水域
            foreach (var grp in inst.berthGroups)
            {
                int areaId = grp.areaLoc.uuid;
                for (int t = 1; t + 1 <= T; t++)
                {
                    var from = net.GetVertex(areaId, t);
                    var to = net.GetVertex(areaId, t + 1);
                    if (from != null && to != null)
                        AddArc(net, ArcType.Waiting, from, to, 1, grp.berthId);
                }
            }
        }

        #endregion

        #region 弧构建辅助

        /// <summary>
        /// 创建弧并挂接到两端节点的 outArcs/inArcs
        /// </summary>
        private cArc AddArc(cNetwork net, int arcType, cVertex inV, cVertex outV,
            double cost, int berthId = -1, int layer = -1)
        {
            var arc = new cArc
            {
                uuid = _nextArcUuid++,
                type = arcType,
                inVertex = inV,
                outVertex = outV,
                cost_orig = cost,
                cost_dual = 0,
                berthId = berthId,
                layer = layer
            };
            net.m_arcs.Add(arc);
            net.arcMap[arc.uuid] = arc;
            inV.outArcs.Add(arc.uuid);
            outV.inArcs.Add(arc.uuid);
            return arc;
        }

        #endregion

        #region 静态打印方法

        public static void PrintDiscreteSummary(DiscreteInstance inst)
        {
            Console.WriteLine("========== DiscreteInstance Summary ==========");
            Console.WriteLine($"T = {inst.timeHorizon}");
            Console.WriteLine($"cLocation 总数: {inst.locations.Count}");

            int totalNodes = 0, totalArcs = 0;
            foreach (var kv in inst.shipNetworks)
            {
                totalNodes += kv.Value.m_vertices.Count;
                totalArcs += kv.Value.m_arcs.Count;
            }
            Console.WriteLine($"cVertex 总数: {totalNodes}");
            Console.WriteLine($"cArc 总数: {totalArcs}");

            Console.WriteLine($"船舶网络数: {inst.shipNetworks.Count}");
            foreach (var kv in inst.shipNetworks)
            {
                var net = kv.Value;
                Console.WriteLine($"  Ship[{kv.Key}]: V={net.m_vertices.Count}, A={net.m_arcs.Count}");
            }
            Console.WriteLine("==============================================");
        }

        #endregion
    }
}