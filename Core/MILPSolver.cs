using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.IO;
using Gurobi;
using TSN_code.Models;

namespace TSN_code.Core
{
    /// <summary>
    /// MILP 求解器 —— 基于新版数据格式 (cLocation / cVertex / cArc / cNetwork)
    /// 
    /// 状态扩展时空网络：每档位 = 等待点 + 服务点，Δt=1 标准化
    /// </summary>
    public class MILPSolver
    {
        private readonly DiscreteInstance _inst;
        private GRBEnv? _env;
        private GRBModel? _model;
        /// <summary> y[shipId][arcUuid] </summary>
        private readonly Dictionary<int, Dictionary<int, GRBVar>> _y = new();
        /// <summary> S[event][shipId][key] where key = tau * 1000 + berthId </summary>
        private readonly Dictionary<string, Dictionary<int, Dictionary<int, GRBVar>>> _S = new();

        public MILPSolver(DiscreteInstance inst) { _inst = inst; }

        public SolveResult Solve(double timeLimitSeconds = 300)
        {
            try
            {
                _env = new GRBEnv("tsn_bap.log");
                _env.Set(GRB.IntParam.OutputFlag, 1);
                _model = new GRBModel(_env);
                _model.Set(GRB.DoubleParam.TimeLimit, timeLimitSeconds);
                _model.Set(GRB.DoubleParam.MIPGap, 0.01);

                Console.WriteLine("Building MILP model (v3 state-split)...");
                var sw = Stopwatch.StartNew();

                CreateDecisionVariables();
                CreateStateVariables();
                BuildObjective();
                BuildFlowConservation();                        // C1
                BuildChannelExclusivity();                      // C2
                BuildInPortCapacity();                          // C3
                BuildManeuveringAreaCapacity();                 // C4
                BuildMultiLayerNesting();                       // C5
                BuildBerthWorkReadyExclusivity();               // C6
                BuildEventUniqueness();                         // C7
                BuildDurationContinuity();                      // C8
                BuildSequentialOrder();                         // C9
                BuildStateMapping();                            // S-y mapping

                _model.Update();
                Console.WriteLine($"Model built in {sw.Elapsed.TotalSeconds:F2}s");
                Console.WriteLine($"Constraints: {_model.Get(GRB.IntAttr.NumConstrs)}");
                Console.WriteLine($"Variables: {_model.Get(GRB.IntAttr.NumVars)}");

                Console.WriteLine("Solving...");
                sw.Restart();
                _model.Optimize();

                int status = _model.Get(GRB.IntAttr.Status);
                if (status == GRB.Status.INFEASIBLE)
                {
                    Console.WriteLine("Model infeasible - computing IIS...");
                    _model.ComputeIIS();
                    string iisFile = Path.Combine(AppContext.BaseDirectory, "iis_report.ilp");
                    _model.Write(iisFile);
                    Console.WriteLine($"IIS written to: {iisFile}");
                }
                return ExtractSolution(sw.Elapsed.TotalSeconds);
            }
            catch (GRBException ex)
            {
                Console.Error.WriteLine($"Gurobi error: {ex.ErrorCode} - {ex.Message}");
                return new SolveResult { isFeasible = false };
            }
        }

        #region Variables

        private void CreateDecisionVariables()
        {
            foreach (var kv in _inst.shipNetworks)
            {
                int sid = kv.Key;
                _y[sid] = new Dictionary<int, GRBVar>();
                foreach (var arc in kv.Value.m_arcs)
                    _y[sid][arc.uuid] = _model!.AddVar(0, 1, 0, GRB.BINARY,
                        $"y_{sid}_{arc.uuid}");
            }
        }

        private void CreateStateVariables()
        {
            string[] evts = { "ready_in", "work", "ready_out" };
            foreach (var evt in evts)
            {
                _S[evt] = new Dictionary<int, Dictionary<int, GRBVar>>();
                foreach (var vessel in _inst.terminal.m_Vessels)
                {
                    _S[evt][vessel.id] = new Dictionary<int, GRBVar>();
                    int dur = evt == "work" ? vessel.duration_work : vessel.duration_ready;
                    int maxT = _inst.timeHorizon - dur + 1;
                    for (int b = 0; b < _inst.berthGroups.Count; b++)
                        for (int tau = 1; tau <= maxT; tau++)
                        {
                            int key = tau * 1000 + b;
                            _S[evt][vessel.id][key] = _model!.AddVar(0, 1, 0, GRB.BINARY,
                                $"S_{vessel.id}_{evt}_b{b}_t{tau}");
                        }
                }
            }
        }

        #endregion

        #region Objective

        private void BuildObjective()
        {
            var expr = new GRBLinExpr();
            foreach (var kv in _inst.shipNetworks)
                foreach (var arc in kv.Value.m_arcs)
                    expr.AddTerm(arc.cost_orig, _y[kv.Key][arc.uuid]);
            _model!.SetObjective(expr, GRB.MINIMIZE);
        }

        #endregion

        #region C1: Flow conservation

        private void BuildFlowConservation()
        {
            foreach (var kv in _inst.shipNetworks)
            {
                int sid = kv.Key;
                var net = kv.Value;

                foreach (var v in net.m_vertices)
                {
                    var expr = new GRBLinExpr();
                    foreach (int aId in v.outArcs) expr.AddTerm(1, _y[sid][aId]);
                    foreach (int aId in v.inArcs) expr.AddTerm(-1, _y[sid][aId]);
                    double rhs = v.isSource ? 1 : v.isSink ? -1 : 0;
                    _model!.AddConstr(expr == rhs, $"flow_{sid}_v{v.uuid}");
                }
            }
        }

        #endregion

        #region C2: Channel exclusivity

        /// <summary>
        /// 相邻航道截面 (cj, cj+1) 任一时刻至多1船
        /// </summary>
        private void BuildChannelExclusivity()
        {
            int T = _inst.timeHorizon;
            var chLocs = _inst.channelLocs;

            for (int j = 0; j < chLocs.Count - 1; j++)
            {
                int cj = chLocs[j].uuid, cj1 = chLocs[j + 1].uuid;
                for (int tau = 1; tau <= T; tau++)
                {
                    var expr = new GRBLinExpr();
                    foreach (var kv in _inst.shipNetworks)
                        foreach (var a in kv.Value.m_arcs)
                        {
                            if (a.type != ArcType.Sailing) continue;
                            if (a.inVertex.isSource || a.inVertex.isSink ||
                                a.outVertex.isSource || a.outVertex.isSink) continue;

                            bool fwd = a.inVertex.id_location == cj && a.outVertex.id_location == cj1;
                            bool bwd = a.inVertex.id_location == cj1 && a.outVertex.id_location == cj;
                            if (!fwd && !bwd) continue;

                            if (a.inVertex.id_timeStep <= tau && tau < a.outVertex.id_timeStep)
                                expr.AddTerm(1, _y[kv.Key][a.uuid]);
                        }
                    if (expr.Size > 0)
                        _model!.AddConstr(expr <= 1, $"ch_{cj}_{cj1}_t{tau}");
                }
            }
        }

        #endregion

        #region C3: In-port capacity

        private void BuildInPortCapacity()
        {
            int T = _inst.timeHorizon;
            int inPId = _inst.inPortLoc.uuid;

            for (int tau = 1; tau <= T; tau++)
            {
                var expr = new GRBLinExpr();
                foreach (var kv in _inst.shipNetworks)
                    foreach (var a in kv.Value.m_arcs)
                        if (IsActiveAtSpace(a, inPId, tau))
                            expr.AddTerm(1, _y[kv.Key][a.uuid]);
                if (expr.Size > 0)
                    _model!.AddConstr(expr <= _inst.terminal.inP_cap, $"inP_t{tau}");
            }
        }

        #endregion

        #region C4: Maneuvering area dynamic capacity

        /// <summary>
        /// Σ Z_{area,tau} ≤ N_{c(b)} - (N_{c(b)} - N_b^{outer}) Σ R_{b,tau}
        /// </summary>
        private void BuildManeuveringAreaCapacity()
        {
            int T = _inst.timeHorizon;

            foreach (var grp in _inst.berthGroups)
            {
                int areaId = grp.areaLoc.uuid;
                int N_cb = 2; // 默认正常容量
                double dN = N_cb - _inst.terminal.berth_areaCap[grp.berthId];

                for (int tau = 1; tau <= T; tau++)
                {
                    var expr = new GRBLinExpr();
                    bool any = false;
                    foreach (var kv in _inst.shipNetworks)
                        foreach (var a in kv.Value.m_arcs)
                        {
                            if (!IsActiveAtSpace(a, areaId, tau)) continue;
                            expr.AddTerm(1, _y[kv.Key][a.uuid]);
                            any = true;
                            if ((a.type == ArcType.ReadyIn || a.type == ArcType.ReadyOut) &&
                                a.berthId == grp.berthId)
                                expr.AddTerm(dN, _y[kv.Key][a.uuid]);
                        }
                    if (any)
                        _model!.AddConstr(expr <= N_cb, $"man_b{grp.berthId}_t{tau}");
                }
            }
        }

        #endregion

        #region C5: Multi-layer nesting

        /// <summary>
        /// 嵌套约束：外侧物理占用 ≤ 内侧物理占用，内侧船长 ≥ 外侧船长
        /// Z_{b,i} = wait_i + service_i 的物理占用
        /// </summary>
        private void BuildMultiLayerNesting()
        {
            int T = _inst.timeHorizon;

            foreach (var grp in _inst.berthGroups)
            {
                for (int i = 0; i < grp.waitLocs.Count - 1; i++)
                {
                    int innerWId = grp.waitLocs[i].uuid;
                    int innerSId = grp.serviceLocs[i].uuid;
                    int outerWId = grp.waitLocs[i + 1].uuid;
                    int outerSId = grp.serviceLocs[i + 1].uuid;

                    for (int tau = 1; tau <= T; tau++)
                    {
                        var innerZ = new GRBLinExpr();
                        var innerW = new GRBLinExpr();
                        var outerZ = new GRBLinExpr();
                        var outerW = new GRBLinExpr();

                        foreach (var kv in _inst.shipNetworks)
                        {
                            int sid = kv.Key;
                            int len = kv.Value.vessel.length;
                            foreach (var a in kv.Value.m_arcs)
                            {
                                if (IsActiveAtSpace(a, innerWId, tau) || IsActiveAtSpace(a, innerSId, tau))
                                { innerZ.AddTerm(1, _y[sid][a.uuid]); innerW.AddTerm(len, _y[sid][a.uuid]); }
                                if (IsActiveAtSpace(a, outerWId, tau) || IsActiveAtSpace(a, outerSId, tau))
                                { outerZ.AddTerm(1, _y[sid][a.uuid]); outerW.AddTerm(len, _y[sid][a.uuid]); }
                            }
                        }

                        _model!.AddConstr(outerZ <= innerZ, $"nest_a_b{grp.berthId}_i{i}_t{tau}");
                        _model!.AddConstr(innerW >= outerW, $"nest_b_b{grp.berthId}_i{i}_t{tau}");
                    }
                }
            }
        }

        #endregion

        #region C6: Berth-level work-ready mutual exclusion

        /// <summary>
        /// Σ Z_s + Σ Ready ≤ 1  (Z_s = 服务点活跃弧)
        /// </summary>
        private void BuildBerthWorkReadyExclusivity()
        {
            int T = _inst.timeHorizon;

            foreach (var grp in _inst.berthGroups)
            {
                int areaId = grp.areaLoc.uuid;

                for (int tau = 1; tau <= T; tau++)
                {
                    var workE = new GRBLinExpr();
                    var readyE = new GRBLinExpr();
                    bool any = false;

                    foreach (var kv in _inst.shipNetworks)
                        foreach (var a in kv.Value.m_arcs)
                        {
                            // Z_s: service节点活跃（Working, StartWork, FinishWork）
                            if (a.berthId == grp.berthId &&
                                (a.type == ArcType.Working || a.type == ArcType.StartWork || a.type == ArcType.FinishWork))
                            {
                                foreach (var sLoc in grp.serviceLocs)
                                    if (IsActiveAtSpace(a, sLoc.uuid, tau))
                                    { workE.AddTerm(1, _y[kv.Key][a.uuid]); any = true; break; }
                            }
                            // Ready
                            if ((a.type == ArcType.ReadyIn || a.type == ArcType.ReadyOut) && a.berthId == grp.berthId)
                            {
                                if (IsActiveAtSpace(a, areaId, tau))
                                { readyE.AddTerm(1, _y[kv.Key][a.uuid]); any = true; }
                            }
                        }
                    if (any)
                        _model!.AddConstr(workE + readyE <= 1, $"br_excl_b{grp.berthId}_t{tau}");
                }
            }
        }

        #endregion

        #region C7: Event uniqueness

        private void BuildEventUniqueness()
        {
            string[] evts = { "ready_in", "work", "ready_out" };
            foreach (var v in _inst.terminal.m_Vessels)
                foreach (var ev in evts)
                {
                    var expr = new GRBLinExpr();
                    foreach (var kv2 in _S[ev][v.id]) expr.AddTerm(1, kv2.Value);
                    _model!.AddConstr(expr == 1, $"uniq_{v.id}_{ev}");
                }
        }

        #endregion

        #region C8: Duration continuity

        private void BuildDurationContinuity()
        {
            int T = _inst.timeHorizon;

            foreach (var v in _inst.terminal.m_Vessels)
            {
                int sid = v.id;
                var net = _inst.shipNetworks[sid];
                int work = v.duration_work;
                int ready = v.duration_ready;

                // ---- 作业连续性 ----
                var workTotal = new GRBLinExpr();
                foreach (var grp in _inst.berthGroups)
                {
                    for (int tau = 1; tau <= T - work + 1; tau++)
                    {
                        int sKey = tau * 1000 + grp.berthId;
                        if (!_S["work"][sid].TryGetValue(sKey, out var sv)) continue;
                        for (int tp = tau; tp < tau + work; tp++)
                        {
                            var ze = new GRBLinExpr();
                            foreach (var sLoc in grp.serviceLocs)
                                foreach (var a in net.m_arcs)
                                    if (a.berthId == grp.berthId &&
                                        (a.type == ArcType.Working || a.type == ArcType.StartWork || a.type == ArcType.FinishWork) &&
                                        IsActiveAtSpace(a, sLoc.uuid, tp))
                                        ze.AddTerm(1, _y[sid][a.uuid]);
                            _model!.AddConstr(ze >= sv, $"wc_{sid}_b{grp.berthId}_t{tau}_tp{tp}");
                        }
                    }
                    foreach (var sLoc in grp.serviceLocs)
                        for (int tau = 1; tau <= T; tau++)
                            foreach (var a in net.m_arcs)
                                if (a.berthId == grp.berthId &&
                                    (a.type == ArcType.Working || a.type == ArcType.StartWork || a.type == ArcType.FinishWork) &&
                                    IsActiveAtSpace(a, sLoc.uuid, tau))
                                    workTotal.AddTerm(1, _y[sid][a.uuid]);
                }
                _model!.AddConstr(workTotal == work, $"wTot_{sid}");

                // ---- 靠离泊准备连续性 ----
                var readyTotal = new GRBLinExpr();
                foreach (var grp in _inst.berthGroups)
                {
                    int areaId = grp.areaLoc.uuid;
                    // ReadyIn
                    for (int tau = 1; tau <= T - ready + 1; tau++)
                    {
                        int sKey = tau * 1000 + grp.berthId;
                        if (!_S["ready_in"][sid].TryGetValue(sKey, out var sv)) continue;
                        for (int tp = tau; tp < tau + ready; tp++)
                        {
                            var ze = new GRBLinExpr();
                            foreach (var a in net.m_arcs)
                                if (a.type == ArcType.ReadyIn && a.berthId == grp.berthId && IsActiveAtSpace(a, areaId, tp))
                                    ze.AddTerm(1, _y[sid][a.uuid]);
                            _model!.AddConstr(ze >= sv, $"ric_{sid}_b{grp.berthId}_t{tau}_tp{tp}");
                        }
                    }
                    // ReadyOut
                    for (int tau = 1; tau <= T - ready + 1; tau++)
                    {
                        int sKey = tau * 1000 + grp.berthId;
                        if (!_S["ready_out"][sid].TryGetValue(sKey, out var sv)) continue;
                        for (int tp = tau; tp < tau + ready; tp++)
                        {
                            var ze = new GRBLinExpr();
                            foreach (var a in net.m_arcs)
                                if (a.type == ArcType.ReadyOut && a.berthId == grp.berthId && IsActiveAtSpace(a, areaId, tp))
                                    ze.AddTerm(1, _y[sid][a.uuid]);
                            _model!.AddConstr(ze >= sv, $"roc_{sid}_b{grp.berthId}_t{tau}_tp{tp}");
                        }
                    }
                    // total ready time
                    for (int tau = 1; tau <= T; tau++)
                        foreach (var a in net.m_arcs)
                            if ((a.type == ArcType.ReadyIn || a.type == ArcType.ReadyOut) && a.berthId == grp.berthId &&
                                IsActiveAtSpace(a, areaId, tau))
                                readyTotal.AddTerm(1, _y[sid][a.uuid]);
                }
                _model!.AddConstr(readyTotal == 2 * ready, $"rTot_{sid}");
            }
        }

        #endregion

        #region C9: Sequential order

        private void BuildSequentialOrder()
        {
            int T = _inst.timeHorizon;
            foreach (var v in _inst.terminal.m_Vessels)
            {
                int sid = v.id;
                var rin = new GRBLinExpr(); var w = new GRBLinExpr(); var rout = new GRBLinExpr();

                foreach (var grp in _inst.berthGroups)
                {
                    for (int tau = 1; tau <= T - v.duration_ready + 1; tau++)
                    {
                        if (_S["ready_in"][sid].TryGetValue(tau * 1000 + grp.berthId, out var rv)) rin.AddTerm(tau, rv);
                        if (_S["ready_out"][sid].TryGetValue(tau * 1000 + grp.berthId, out var ov)) rout.AddTerm(tau, ov);
                    }
                    for (int tau = 1; tau <= T - v.duration_work + 1; tau++)
                        if (_S["work"][sid].TryGetValue(tau * 1000 + grp.berthId, out var wv)) w.AddTerm(tau, wv);
                }
                _model!.AddConstr(w >= rin + v.duration_ready, $"ord_RinW_{sid}");
                _model!.AddConstr(rout >= w + v.duration_work, $"ord_WRout_{sid}");
            }
        }

        #endregion

        #region State Mapping

        private void BuildStateMapping()
        {
            int T = _inst.timeHorizon;
            foreach (var v in _inst.terminal.m_Vessels)
            {
                int sid = v.id;
                var net = _inst.shipNetworks[sid];

                foreach (var grp in _inst.berthGroups)
                {
                    int areaId = grp.areaLoc.uuid;
                    int outerWId = grp.outerWaitLoc?.uuid ?? -1;

                    // ReadyIn: S^{ready_in} → ReadyIn arc starting at area at tau
                    for (int tau = 1; tau <= T - v.duration_ready + 1; tau++)
                    {
                        int sKey = tau * 1000 + grp.berthId;
                        if (!_S["ready_in"][sid].TryGetValue(sKey, out var sv)) continue;
                        var expr = new GRBLinExpr();
                        foreach (var a in net.m_arcs)
                            if (a.type == ArcType.ReadyIn && a.berthId == grp.berthId &&
                                a.inVertex.id_location == areaId && a.inVertex.id_timeStep == tau)
                                expr.AddTerm(1, _y[sid][a.uuid]);
                        _model!.AddConstr(sv <= expr, $"mRin_{sid}_b{grp.berthId}_t{tau}");
                    }

                    // Work: S^{work} → StartWork arc (w, tau-1) → (s, tau)
                    for (int tau = 1; tau <= T - v.duration_work + 1; tau++)
                    {
                        int sKey = tau * 1000 + grp.berthId;
                        if (!_S["work"][sid].TryGetValue(sKey, out var sv)) continue;
                        var expr = new GRBLinExpr();
                        foreach (var a in net.m_arcs)
                            if (a.type == ArcType.StartWork && a.berthId == grp.berthId &&
                                a.inVertex.id_timeStep == tau - 1 && a.outVertex.id_timeStep == tau)
                                expr.AddTerm(1, _y[sid][a.uuid]);
                        _model!.AddConstr(sv <= expr, $"mW_{sid}_b{grp.berthId}_t{tau}");
                    }

                    // ReadyOut: S^{ready_out} → ReadyOut arc starting at outerWait at tau
                    for (int tau = 1; tau <= T - v.duration_ready + 1; tau++)
                    {
                        int sKey = tau * 1000 + grp.berthId;
                        if (!_S["ready_out"][sid].TryGetValue(sKey, out var sv)) continue;
                        var expr = new GRBLinExpr();
                        foreach (var a in net.m_arcs)
                            if (a.type == ArcType.ReadyOut && a.berthId == grp.berthId &&
                                a.inVertex.id_location == outerWId && a.inVertex.id_timeStep == tau)
                                expr.AddTerm(1, _y[sid][a.uuid]);
                        _model!.AddConstr(sv <= expr, $"mRout_{sid}_b{grp.berthId}_t{tau}");
                    }
                }
            }
        }

        #endregion

        #region Helpers

        /// <summary>
        /// 判断弧 a 在时刻 tau 是否占用物理位置 locId
        /// </summary>
        private bool IsActiveAtSpace(cArc a, int locId, int tau)
        {
            int tFrom = a.inVertex.id_timeStep;
            int tTo = a.outVertex.id_timeStep;
            int locFrom = a.inVertex.id_location;
            int locTo = a.outVertex.id_location;

            // 短弧（Δt=1）：仅 from-node 有效
            bool isShortArc = a.type == ArcType.Waiting || a.type == ArcType.StartWork ||
                              a.type == ArcType.Working || a.type == ArcType.FinishWork ||
                              a.type == ArcType.Shifting || a.type == ArcType.SourceSink;

            if (a.inVertex.isSource || a.outVertex.isSink) return false;

            if (isShortArc)
            {
                if (locFrom == locId && tFrom <= tau && tau < tTo) return true;
            }
            else
            {
                // 长弧：from 和 to 两侧都检查
                if (locFrom == locId && tFrom <= tau && tau < tTo) return true;
                if (locTo == locId && tFrom <= tau && tau < tTo) return true;
            }
            return false;
        }

        private SolveResult ExtractSolution(double solverTime)
        {
            var r = new SolveResult { solverTime = solverTime };
            try
            {
                int st = _model!.Get(GRB.IntAttr.Status);
                if (st == GRB.Status.OPTIMAL || st == GRB.Status.SUBOPTIMAL || st == GRB.Status.TIME_LIMIT)
                {
                    r.isFeasible = true;
                    r.objectiveValue = _model.Get(GRB.DoubleAttr.ObjVal);
                    r.mipGap = (int)(_model.Get(GRB.DoubleAttr.MIPGap) * 10000) / 100;
                    foreach (var kv in _inst.shipNetworks)
                    {
                        int sid = kv.Key;
                        r.arcFlow[sid] = new Dictionary<int, double>();
                        r.shipTrajectories[sid] = new List<cArc>();
                        foreach (var a in kv.Value.m_arcs)
                        {
                            double val = _y[sid][a.uuid].Get(GRB.DoubleAttr.X);
                            r.arcFlow[sid][a.uuid] = val;
                            if (val > 0.5) r.shipTrajectories[sid].Add(a);
                        }
                    }
                }
                else { r.isFeasible = false; }
            }
            catch { r.isFeasible = false; }
            return r;
        }

        public void Dispose() { _model?.Dispose(); _env?.Dispose(); }

        #endregion
    }
}