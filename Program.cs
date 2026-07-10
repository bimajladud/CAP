using System;
using System.Collections.Generic;
using System.Linq;
using TSN_code.Core;
using TSN_code.Models;

namespace TSN_code
{
    class Program
    {
        static void Main(string[] args)
        {
            Console.WriteLine("=== BAP State-Split TSN (v3): 统一配置 → cTerminal → DiscreteBuilder → MILP ===");
            Console.WriteLine("1泊位 x 2档位 x 3船（大船内层 / 中船外层 / 小船外层）\n");
            try
            {
                // Step 1: 生成算例
                InstanceGenerator gen = new InstanceGenerator();

                // 码头静态参数
                TerminalCfg termCfg = new TerminalCfg
                {
                    wayLength = 2,
                    numBerths = 1,
                    gearCaps  = new int[] { 2 },   // 2 档位
                    areaCaps  = new int[] { 1 },
                    distances = new int[] { 1 },
                    inPCap    = 3,
                };

                // 手动指定 3 艘确定性的船舶
                List<cVessel> manualShips = new List<cVessel>
                {
                    new cVessel { id = 0, time_outP = 1, length = 230, duration_work = 12, duration_ready = 2,
                        time_tidal_starts = new List<int>{1, 20}, time_tidal_ends = new List<int>{8, 28} },
                    new cVessel { id = 1, time_outP = 1, length = 180, duration_work = 8,  duration_ready = 2,
                        time_tidal_starts = new List<int>{5},      time_tidal_ends = new List<int>{15} },
                    new cVessel { id = 2, time_outP = 2, length = 140, duration_work = 6,  duration_ready = 2 },
                };
                cTerminal terminal = gen.GenerateWithManualShips(termCfg, manualShips);

                // 纯随机方式：
                // VesselCfg vCfg = new VesselCfg { numShips = 6, tidalProb = 0.5 };
                // cTerminal terminal = gen.Generate(termCfg, vCfg, new Random(42));

                InstanceGenerator.PrintTerminalSummary(terminal);
                Console.WriteLine();

                // Step 2: 离散化 → DiscreteInstance
                int timeHorizon = 50;
                DiscreteBuilder builder = new DiscreteBuilder(terminal, timeHorizon);
                DiscreteInstance inst = builder.Build();
                DiscreteBuilder.PrintDiscreteSummary(inst);
                Console.WriteLine();

                // Step 3: 求解
                MILPSolver solver = new MILPSolver(inst);
                SolveResult result = solver.Solve(timeLimitSeconds: 300);
                Console.WriteLine();

                if (result.isFeasible)
                {
                    result.PrintSummary();
                    Console.WriteLine();
                    PrintOccupancyTable(inst, result);
                }
                else
                {
                    Console.WriteLine("*** 无可行解 ***");
                }
                solver.Dispose();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
            }
            Console.WriteLine("\n按任意键退出...");
            Console.ReadKey();
        }

        #region 占用表输出

        static void PrintOccupancyTable(DiscreteInstance inst, SolveResult rst)
        {
            int T = inst.timeHorizon;
            BerthLocationGroup grp = inst.berthGroups[0];

            Console.WriteLine("==================== 状态裂变占用表 ====================\n");
            Console.Write("T:      ");
            for (int t = 1; t <= T; t++) Console.Write(t % 10 == 0 ? (t / 10).ToString() : " ");
            Console.WriteLine();

            for (int i = 0; i < grp.waitLocs.Count; i++)
            {
                int wId = grp.waitLocs[i].uuid;
                int sId = grp.serviceLocs[i].uuid;

                Console.Write(("W_L" + (i + 1) + "(w)").PadRight(9));
                for (int tau = 1; tau <= T; tau++) Console.Write(GetArcChar(rst, wId, tau, TypeKind.Wait));
                Console.WriteLine();

                Console.Write(("S_L" + (i + 1) + "(s)").PadRight(9));
                for (int tau = 1; tau <= T; tau++) Console.Write(GetArcChar(rst, sId, tau, TypeKind.Svc));
                Console.WriteLine();
            }

            Console.Write("Area    ".PadRight(9));
            for (int tau = 1; tau <= T; tau++) Console.Write(GetArcChar(rst, grp.areaLoc.uuid, tau, TypeKind.Area));
            Console.WriteLine("\n");

            Console.WriteLine("符号: w/a=Wait, W=Working, *=StartWork, #=FinishWork, R/r/e=ReadyIn/Out, >=Shifting");
            Console.WriteLine("      0=BigShip(大写), 1=MidShip(小写), 2=SmallShip(特殊符号)\n");

            foreach (cVessel v in inst.terminal.m_Vessels)
                PrintShipTrace(v, inst, rst);
        }

        enum TypeKind { Wait, Svc, Area }

        static char GetArcChar(SolveResult rst, int locId, int tau, TypeKind kind)
        {
            foreach (KeyValuePair<int, List<cArc>> kv in rst.shipTrajectories)
                foreach (cArc a in kv.Value)
                    if (ArcAct(a, locId, tau))
                    {
                        char raw;
                        switch (a.type)
                        {
                            case ArcType.Waiting:    raw = (kind == TypeKind.Area) ? 'a' : 'w'; break;
                            case ArcType.Working:    raw = 'W'; break;
                            case ArcType.StartWork:  raw = '*'; break;
                            case ArcType.FinishWork: raw = '#'; break;
                            case ArcType.ReadyIn:    raw = (kind == TypeKind.Area) ? 'r' : 'R'; break;
                            case ArcType.ReadyOut:   raw = (kind == TypeKind.Area) ? 'e' : 'R'; break;
                            case ArcType.Shifting:   raw = '>'; break;
                            case ArcType.Sailing:    raw = (kind == TypeKind.Area) ? 's' : 'S'; break;
                            default:                 raw = '-'; break;
                        }
                        return ShipChar(kv.Key, raw);
                    }
            return '.';
        }

        static char ShipChar(int shipId, char c)
        {
            switch (shipId)
            {
                case 0: return c;
                case 1: return char.ToLower(c);
                case 2:
                    switch (c)
                    {
                        case 'W': return '@';
                        case 'R': return '$';
                        case 'w': return '%';
                        case '*': return 'α';
                        case '#': return 'β';
                        default:  return '~';
                    }
                default: return c;
            }
        }

        static bool ArcAct(cArc a, int locId, int tau)
        {
            if (a.inVertex.isSource || a.outVertex.isSink) return false;
            int tf = a.inVertex.id_timeStep;
            int tt = a.outVertex.id_timeStep;
            int lf = a.inVertex.id_location;
            int lt = a.outVertex.id_location;
            bool isShort = a.type == ArcType.Waiting
                        || a.type == ArcType.StartWork
                        || a.type == ArcType.Working
                        || a.type == ArcType.FinishWork
                        || a.type == ArcType.Shifting
                        || a.type == ArcType.SourceSink;
            if (isShort) return lf == locId && tf <= tau && tau < tt;
            return (lf == locId && tf <= tau && tau < tt) || (lt == locId && tf <= tau && tau < tt);
        }

        static void PrintShipTrace(cVessel vessel, DiscreteInstance inst, SolveResult rst)
        {
            Console.WriteLine("--- Ship[" + vessel.id + "] L=" + vessel.length
                + " work=" + vessel.duration_work + " ready=" + vessel.duration_ready + " ---");
            if (!rst.shipTrajectories.TryGetValue(vessel.id, out List<cArc> arcs) || arcs.Count == 0)
            { Console.WriteLine("  无轨迹\n"); return; }
            foreach (cArc a in arcs.OrderBy(a => a.inVertex.id_timeStep))
            {
                string desc = "";
                if (a.type == ArcType.SourceSink && a.inVertex.isSource)
                    desc = "Enter T=" + a.outVertex.id_timeStep + " @" + LocName(inst, a.outVertex.id_location);
                else if (a.type == ArcType.SourceSink && a.outVertex.isSink)
                    desc = "Leave T=" + a.inVertex.id_timeStep + " <- " + LocName(inst, a.inVertex.id_location);
                else if (a.type == ArcType.Sailing)
                    desc = "Sail  " + LocName(inst, a.inVertex.id_location) + "[T" + a.inVertex.id_timeStep + "]->" + LocName(inst, a.outVertex.id_location) + "[T" + a.outVertex.id_timeStep + "]";
                else if (a.type == ArcType.ReadyIn)
                    desc = "READY_IN  " + LocName(inst, a.inVertex.id_location) + "[T" + a.inVertex.id_timeStep + "]->" + LocName(inst, a.outVertex.id_location) + "[T" + a.outVertex.id_timeStep + "]";
                else if (a.type == ArcType.ReadyOut)
                    desc = "READY_OUT " + LocName(inst, a.inVertex.id_location) + "[T" + a.inVertex.id_timeStep + "]->" + LocName(inst, a.outVertex.id_location) + "[T" + a.outVertex.id_timeStep + "]";
                else if (a.type == ArcType.Shifting)
                    desc = "SHIFT " + LocName(inst, a.inVertex.id_location) + "[T" + a.inVertex.id_timeStep + "]->" + LocName(inst, a.outVertex.id_location) + "[T" + a.outVertex.id_timeStep + "]";
                else if (a.type == ArcType.StartWork)
                    desc = "START_WORK " + LocName(inst, a.inVertex.id_location) + "->" + LocName(inst, a.outVertex.id_location) + "[T" + a.outVertex.id_timeStep + "]";
                else if (a.type == ArcType.Working)
                    desc = "WORK   " + LocName(inst, a.inVertex.id_location) + "[T" + a.inVertex.id_timeStep + "->" + a.outVertex.id_timeStep + "]";
                else if (a.type == ArcType.FinishWork)
                    desc = "FINISH_WORK " + LocName(inst, a.inVertex.id_location) + "->" + LocName(inst, a.outVertex.id_location) + "[T" + a.outVertex.id_timeStep + "]";
                else if (a.type == ArcType.Waiting)
                    desc = "WAIT   " + LocName(inst, a.inVertex.id_location) + "[T" + a.inVertex.id_timeStep + "->" + a.outVertex.id_timeStep + "]";
                else
                    desc = "Arc[" + a.uuid + "] t=" + a.type;
                Console.WriteLine("  " + desc);
            }
            Console.WriteLine();
        }

        static string LocName(DiscreteInstance inst, int locId)
        {
            if (!inst.locationMap.TryGetValue(locId, out cLocation loc))
                return "loc" + locId;
            switch (loc.type)
            {
                case LocationType.OutPort: return "outP";
                case LocationType.Channel: return "ch[" + loc.subIndex + "]";
                case LocationType.InPort:  return "inP";
                case LocationType.Berth:
                    string prefix = "b" + LocationHelper.DecodeBerthId(loc.subIndex) + "_";
                    if (LocationHelper.IsAreaNode(loc.subIndex))    return prefix + "area";
                    if (LocationHelper.IsWaitNode(loc.subIndex))    return prefix + "w" + LocationHelper.DecodeLayerIndex(loc.subIndex);
                    if (LocationHelper.IsServiceNode(loc.subIndex)) return prefix + "s" + LocationHelper.DecodeLayerIndex(loc.subIndex);
                    return prefix + "?";
                default: return "loc" + locId;
            }
        }

        #endregion
    }
}