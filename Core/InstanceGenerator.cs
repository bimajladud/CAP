using System;
using System.Collections.Generic;
using TSN_code.Models;

namespace TSN_code.Core
{
    /// <summary>
    /// 码头静态输入参数配置。
    /// 
    /// 所有字段均提供默认值——用户只需覆盖需要变更的字段，其余自动沿用默认。
    /// 
    /// 使用示例：
    /// <code>
    ///   TerminalCfg cfg = new TerminalCfg
    ///   {
    ///       wayLength = 3,        // 覆盖默认值 5
    ///       numBerths = 2,        // 覆盖默认值 3
    ///       // gearCaps、areaCaps、distances 未显式设置则自动使用 {1,1,1}
    ///   };
    /// </code>
    /// </summary>
    public class TerminalCfg
    {
        /// <summary>
        /// 航道离散点数量 |w|（即 c^{way} 元胞个数）。
        /// 默认值：5。
        /// 每个离散点对应一个 cLocation（type=1, subIndex=0..wayLength-1），
        /// 两个相邻离散点之间构成航道截面，用于施加单向航道排他约束。
        /// </summary>
        public int wayLength = 5;

        /// <summary>
        /// 泊位总数 |B|。
        /// 默认值：3。
        /// 决定 gearCaps / areaCaps / distances 被 Expand() 补齐后的长度。
        /// </summary>
        public int numBerths = 3;

        /// <summary>
        /// 各泊位的最大多档靠泊船数 N_b^{inner}。
        /// 默认值：{1, 1, 1}（每个泊位 1 个档位）。
        /// 索引 0 对应泊位 0，若数组长度小于 numBerths，则末尾值自动补齐。
        /// 值 > 1 表示允许嵌套靠泊（外档可以等内档完成后再驶入）。
        /// </summary>
        public int[] gearCaps = { 1, 1, 1 };

        /// <summary>
        /// 各泊位靠离泊状态下操纵水域的残余容量 N_b^{outer}。
        /// 默认值：{1, 1, 1}。
        /// 当有船舶正在该泊位执行靠泊/离泊准备时，该泊位关联的水域
        /// 容量从正常的 N_cb=2 动态衰减至 N_b^{outer}（通常为 1）。
        /// </summary>
        public int[] areaCaps = { 1, 1, 1 };

        /// <summary>
        /// 各泊位距离内锚地 c^{inP} 的距离（离散点偏移数）。
        /// 默认值：{1, 1, 1}。
        /// 当前实现中该字段为预留字段，航行弧统一使用 Δt=1 跨越相邻元胞，
        /// 尚未根据 distance 生成异构航行弧。后续可扩展为变长航行弧。
        /// </summary>
        public int[] distances = { 1, 1, 1 };

        /// <summary>
        /// 内锚地 c^{inP} 最大允许同时停泊的船舶数量 N^{inP}。
        /// 默认值：3。
        /// 对应 MILP 文档中的约束 C4（港内锚地容量约束）。
        /// </summary>
        public int inPCap = 3;
    }

    /// <summary>
    /// 船舶随机生成的区间控制参数。
    /// 
    /// 所有字段均提供默认值。若希望某一属性对所有船舶取固定值，
    /// 只需将对应的 Min/Max 设为同一值即可。
    /// 
    /// 潮汐窗口由 5 个参数联合控制：tidalProb（是否生成）、
    /// tidalWinCountMin/Max（窗口个数范围）、tidalWinDurMin/Max（窗口持续时间范围）、
    /// tidalSpanAfterArrival（窗口允许延伸的最大时间跨度）。
    /// 
    /// 使用示例：
    /// <code>
    ///   VesselCfg cfg = new VesselCfg
    ///   {
    ///       numShips   = 10,                 // 覆盖默认 6
    ///       lenMin = 200, lenMax = 200,      // 所有船舶长度固定为 200
    ///       tidalProb  = 0.0,                // 不生成任何潮汐窗口
    ///   };
    /// </code>
    /// </summary>
    public class VesselCfg
    {
        /// <summary>
        /// 需生成的船舶总数 |K|。
        /// 默认值：6。
        /// 船舶 id 从 0 开始连续编号至 numShips-1。
        /// </summary>
        public int numShips = 6;

        // ==================== 船舶属性随机范围 ====================

        /// <summary>
        /// 船长 l_k 的下界（含），单位与航道/泊位尺度一致。
        /// 默认值：100。
        /// 船长影响多档靠泊嵌套约束（内侧船长 &ge; 外侧船长）。
        /// </summary>
        public int lenMin = 100;

        /// <summary>
        /// 船长 l_k 的上界（含）。
        /// 默认值：300。
        /// Random.Next(min, max+1) 在 [lenMin, lenMax] 内均匀取值。
        /// </summary>
        public int lenMax = 300;

        /// <summary>
        /// 装卸作业时长 t_k^{work} 的下界（含），单位：时间步 Δt。
        /// 默认值：3。
        /// 船舶必须在服务点 s_{b,i} 上连续累积 duration_work 个时间步才算完成作业。
        /// </summary>
        public int workMin = 3;

        /// <summary>
        /// 装卸作业时长 t_k^{work} 的上界（含）。
        /// 默认值：10。
        /// </summary>
        public int workMax = 10;

        /// <summary>
        /// 靠离泊准备时长 t_k^{ready} 的下界（含），单位：时间步 Δt。
        /// 默认值：1。
        /// 每次靠泊或离泊时，船舶需连续占用操纵水域 duration_ready 步。
        /// </summary>
        public int readyMin = 1;

        /// <summary>
        /// 靠离泊准备时长 t_k^{ready} 的上界（含）。
        /// 默认值：4。
        /// </summary>
        public int readyMax = 4;

        /// <summary>
        /// 船舶到达港外交叉口 c^{outP} 的最早时刻（含）。
        /// 默认值：1。
        /// 船舶在 time_outP 之前不能进入系统（Source→outPort 的弧仅对 t>=arrival 开放）。
        /// </summary>
        public int arrivalMin = 1;

        /// <summary>
        /// 船舶到达港外交叉口 c^{outP} 的最晚时刻（含）。
        /// 默认值：10。
        /// </summary>
        public int arrivalMax = 10;

        // ==================== 潮汐窗口控制 ====================

        /// <summary>
        /// 每艘船拥有至少一个潮汐窗口的概率，取值范围 [0, 1]。
        /// 默认值：0.5（约一半的船舶有潮汐窗口）。
        /// 置为 0 则不为任何船舶生成潮汐窗口。
        /// 
        /// 潮汐窗口的含义：船舶只能在指定的连续时间区间内进入航道，
        /// 区间外无法通过航道。这对应于实际港口中的潮汐限制。
        /// 
        /// 注意：当前 MILP 求解器尚未实现潮汐约束的建模，
        /// 此处仅进行数据生成，为后续扩展预留。
        /// </summary>
        public double tidalProb = 0.5;

        /// <summary>
        /// 当某艘船满足潮汐条件时，为其生成的潮汐窗口数量下界（含）。
        /// 默认值：1。
        /// </summary>
        public int tidalWinCountMin = 1;

        /// <summary>
        /// 潮汐窗口数量上界（含）。
        /// 默认值：2。
        /// 实际个数在 [tidalWinCountMin, tidalWinCountMax] 内均匀随机。
        /// </summary>
        public int tidalWinCountMax = 2;

        /// <summary>
        /// 单个潮汐窗口持续时长下界（含），单位：时间步 Δt。
        /// 默认值：3。
        /// </summary>
        public int tidalWinDurMin = 3;

        /// <summary>
        /// 单个潮汐窗口持续时长上界（含）。
        /// 默认值：6。
        /// 窗口结束时刻 = 窗口起始时刻 + 持续时长。
        /// </summary>
        public int tidalWinDurMax = 6;

        /// <summary>
        /// 潮汐窗口起始点可超出船舶 arrival 的最大时间跨度。
        /// 默认值：20。
        /// 
        /// 对于船舶 k，窗口起始时刻在 [time_outP, time_outP + tidalSpanAfterArrival) 内
        /// 均匀随机选取，确保潮汐窗口与船舶到达时间有一定重叠。
        /// </summary>
        public int tidalSpanAfterArrival = 20;
    }

    /// <summary>
    /// BAP 算例生成器 —— 从配置对象生成 cTerminal 输入数据。
    /// 
    /// 本类是无状态的：不持有任何 Random 实例，所有随机性
    /// 由调用方通过方法参数显式传入。配置（静态参数）与
    /// 随机生成（动态参数）严格分离。
    /// 
    /// 两种生成模式：
    /// <list type="number">
    ///   <item>
    ///     <description>
    ///       <b>纯随机模式</b>：调用 <see cref="Generate"/>，
    ///       船舶属性由 VesselCfg 中的随机范围控制。
    ///     </description>
    ///   </item>
    ///   <item>
    ///     <description>
    ///       <b>手动模式</b>：调用 <see cref="GenerateWithManualShips"/>，
    ///       码头部分沿用 TerminalCfg，船舶列表由用户直接提供（不调用随机数）。
    ///       适用于需要确定性场景的调试和回归测试。
    ///     </description>
    ///   </item>
    /// </list>
    /// 
    /// 典型用法：
    /// <code>
    ///   InstanceGenerator gen = new InstanceGenerator();
    ///
    ///   // === 纯随机 ===
    ///   TerminalCfg termCfg = new TerminalCfg { wayLength = 3, numBerths = 2 };
    ///   VesselCfg   vCfg    = new VesselCfg   { numShips = 6 };
    ///   cTerminal t = gen.Generate(termCfg, vCfg, new Random(42));
    ///
    ///   // === 手动指定 ===
    ///   List<cVessel> ships = new List<cVessel>
    ///   {
    ///       new cVessel { id=0, time_outP=1, length=230, duration_work=12, duration_ready=2 }
    ///   };
    ///   cTerminal t2 = gen.GenerateWithManualShips(termCfg, ships);
    /// </code>
    /// </summary>
    public class InstanceGenerator
    {
        /// <summary>
        /// 根据码头配置、船舶配置以及外部传入的 Random 实例生成一个
        /// 完整的 cTerminal 算例。
        /// 
        /// 生成流程：
        /// <list type="bullet">
        ///   <item>调用 <see cref="BuildTerminal"/> 构建码头（航道+泊位+容量），
        ///        所有数组经 <see cref="Expand"/> 补齐至 numBerths 长度。</item>
        ///   <item>循环 numShips 次，对每艘船舶：</item>
        ///   <item>- 在 [lenMin, lenMax] 内随机生成长度</item>
        ///   <item>- 在 [workMin, workMax] 内随机生成作业时长</item>
        ///   <item>- 在 [readyMin, readyMax] 内随机生成准备时长</item>
        ///   <item>- 在 [arrivalMin, arrivalMax] 内随机生成到达时刻</item>
        ///   <item>- 以 tidalProb 概率随机生成 1~2 个潮汐窗口</item>
        /// </list>
        /// </summary>
        /// <param name="termCfg">
        /// 码头静态配置，包含航道长度、泊位数量与容量等参数。不会被本方法修改。
        /// </param>
        /// <param name="vCfg">
        /// 船舶随机范围配置，定义各属性的取值区间及潮汐窗口参数。
        /// 不会被本方法修改。
        /// </param>
        /// <param name="rng">
        /// 外部传入的随机数生成器。所有随机取值（船长、作业时间、到达时刻、
        /// 潮汐窗口）均从此实例获取，因此调用方可完全控制随机种子，
        /// 实现确定性复现。
        /// </param>
        /// <returns>
        /// 填充完毕的 <see cref="cTerminal"/> 实例，可直接传给
        /// <see cref="DiscreteBuilder"/> 进行离散化。
        /// </returns>
        public cTerminal Generate(TerminalCfg termCfg, VesselCfg vCfg, Random rng)
        {
            // 1. 构建码头（航道 + 泊位 + 容量）
            cTerminal term = BuildTerminal(termCfg);

            // 2. 逐船生成随机属性
            for (int k = 0; k < vCfg.numShips; k++)
            {
                // 船舶基本属性：id 连续编号，其余从配置的随机范围内取值
                cVessel ship = new cVessel
                {
                    id             = k,
                    length         = rng.Next(vCfg.lenMin, vCfg.lenMax + 1),
                    duration_work  = rng.Next(vCfg.workMin, vCfg.workMax + 1),
                    duration_ready = rng.Next(vCfg.readyMin, vCfg.readyMax + 1),
                    time_outP      = rng.Next(vCfg.arrivalMin, vCfg.arrivalMax + 1),
                };

                // 3. 潮汐窗口生成
                //    判定概率 → 随机选择窗口个数 → 逐个生成起始和持续时长
                if (vCfg.tidalProb > 0.0 && rng.NextDouble() < vCfg.tidalProb)
                {
                    int nWin = rng.Next(vCfg.tidalWinCountMin, vCfg.tidalWinCountMax + 1);
                    for (int w = 0; w < nWin; w++)
                    {
                        // 窗口起始在 [arrival, arrival + tidalSpanAfterArrival) 区间内
                        int start = rng.Next(ship.time_outP,
                            ship.time_outP + vCfg.tidalSpanAfterArrival);
                        int dur = rng.Next(vCfg.tidalWinDurMin, vCfg.tidalWinDurMax + 1);
                        // 窗口结束 = 起始 + 持续时间
                        ship.time_tidal_starts.Add(start);
                        ship.time_tidal_ends.Add(start + dur);
                    }
                }

                term.m_Vessels.Add(ship);
            }
            return term;
        }

        /// <summary>
        /// 使用用户手动指定的船舶列表生成算例。
        /// 码头（航道+泊位+容量）仍然从 <paramref name="termCfg"/> 按需构建，
        /// 但 <b>不调用任何随机数</b>——船舶完全由调用方控制。
        /// 
        /// 适用场景：
        /// <list type="bullet">
        ///   <item>需要精确控制每条船的属性以复现特定场景</item>
        ///   <item>单元测试与回归测试</item>
        ///   <item>论文中的确定性算例</item>
        /// </list>
        /// </summary>
        /// <param name="termCfg">码头静态配置。</param>
        /// <param name="manualShips">
        /// 手动指定的船舶列表。其中的 cVessel.id 应与预期编号一致
        /// （0, 1, 2, ...）；求解器将按此 id 建立船舶→网络的映射。
        /// </param>
        /// <returns>填充完成的 cTerminal。</returns>
        public cTerminal GenerateWithManualShips(TerminalCfg termCfg, List<cVessel> manualShips)
        {
            cTerminal term = BuildTerminal(termCfg);
            term.m_Vessels = manualShips;
            return term;
        }

        /// <summary>
        /// 根据 TerminalCfg 构建 cTerminal 的码头部分。
        /// 
        /// 核心操作：
        /// <list type="number">
        ///   <item>直接拷贝 wayLength 和 inPCap</item>
        ///   <item>对 distances、gearCaps、areaCaps 调用 <see cref="Expand"/>
        ///        补齐至 numBerths 长度，确保每个泊位都有对应的容量值。</item>
        ///   <item>m_Vessels 初始化为空列表（由上层方法填充）。</item>
        /// </list>
        /// </summary>
        /// <param name="cfg">码头配置。</param>
        /// <returns>码头部分已初始化的 cTerminal。</returns>
        private static cTerminal BuildTerminal(TerminalCfg cfg)
        {
            return new cTerminal
            {
                way_length     = cfg.wayLength,
                inP_cap        = cfg.inPCap,
                // 将用户短数组扩展为目标长度，避免 IndexOutOfRange
                berth_distance = Expand(cfg.distances, cfg.numBerths),
                berth_gearCap  = Expand(cfg.gearCaps,  cfg.numBerths),
                berth_areaCap  = Expand(cfg.areaCaps,  cfg.numBerths),
            };
        }

        /// <summary>
        /// 数组长度对齐工具。
        /// 
        /// 将输入的短数组 <paramref name="src"/> 扩展为恰好 <paramref name="targetLen"/>
        /// 长度的新数组。前 src.Length 个元素原样拷贝，剩余元素全部取 src 的最后一个值。
        /// 
        /// 例如 Expand({2, 3}, 5) 返回 {2, 3, 3, 3, 3}。
        /// 
        /// 这样用户只需为"特殊"泊位提供配置，其余泊位自动跟随末尾值。
        /// </summary>
        /// <param name="src">源数组，长度可以小于、等于或大于 targetLen。</param>
        /// <param name="targetLen">期望输出的数组长度。</param>
        /// <returns>长度恰好为 targetLen 的新 int[]。</returns>
        private static int[] Expand(int[] src, int targetLen)
        {
            int[] dst = new int[targetLen];
            for (int i = 0; i < targetLen; i++)
            {
                // 源数组够长则直接取，否则重复使用最后一个元素
                dst[i] = src[i < src.Length ? i : src.Length - 1];
            }
            return dst;
        }

        /// <summary>
        /// 在控制台打印 cTerminal 的摘要信息。
        /// 
        /// 输出内容：航道长度、内锚地容量、各泊位的档位数/水域残余容量/距离、
        /// 船舶数量及每艘船的长度/作业时间/准备时间/到达时间/潮汐窗口。
        /// 
        /// 此方法为静态方法，可在离散化前快速验证生成的算例是否符合预期。
        /// </summary>
        /// <param name="term">已生成的码头+船舶数据。</param>
        public static void PrintTerminalSummary(cTerminal term)
        {
            Console.WriteLine("========== cTerminal Summary ==========");
            Console.WriteLine("way_length = " + term.way_length);
            Console.WriteLine("inP_cap    = " + term.inP_cap);
            Console.WriteLine("泊位数     = " + term.BerthCount);
            for (int b = 0; b < term.BerthCount; b++)
            {
                Console.WriteLine("  Berth[" + b + "]: dist=" + term.berth_distance[b]
                    + ", gearCap=" + term.berth_gearCap[b]
                    + ", areaCap=" + term.berth_areaCap[b]);
            }
            Console.WriteLine("船舶数     = " + term.m_Vessels.Count);
            foreach (cVessel v in term.m_Vessels)
            {
                string tidal = v.time_tidal_starts.Count > 0
                    ? ", tidal=" + string.Join(",", v.time_tidal_starts)
                      + "~" + string.Join(",", v.time_tidal_ends)
                    : "";
                Console.WriteLine("  Ship[" + v.id + "]: L=" + v.length
                    + ", work=" + v.duration_work
                    + ", ready=" + v.duration_ready
                    + ", arrival=" + v.time_outP + tidal);
            }
            Console.WriteLine("======================================");
        }
    }
}