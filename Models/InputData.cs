using System.Collections.Generic;

namespace TSN_code.Models
{
    /// <summary>
    /// 船舶输入数据（对应文档 cVessel）
    /// </summary>
    public class cVessel
    {
        /// <summary>船舶ID</summary>
        public int id;
        /// <summary>到达港外交叉口的时刻（≥0）</summary>
        public int time_outP;
        /// <summary>船长</summary>
        public int length;
        /// <summary>装卸所需时长（时间步数）</summary>
        public int duration_work;
        /// <summary>进出泊位所需准备时长（时间步数）</summary>
        public int duration_ready;
        /// <summary>进入航道的潮汐窗口开始时刻列表</summary>
        public List<int> time_tidal_starts = new();
        /// <summary>进入航道的潮汐窗口结束时刻列表</summary>
        public List<int> time_tidal_ends = new();
    }

    /// <summary>
    /// 码头输入数据（对应文档 cTerminal）
    /// </summary>
    public class cTerminal
    {
        /// <summary>航道长度（离散点数量）</summary>
        public int way_length;
        /// <summary>各泊位距离内锚地的距离</summary>
        public int[] berth_distance;
        /// <summary>各泊位允许的多档靠泊最大船数 N_b^{inner}</summary>
        public int[] berth_gearCap;
        /// <summary>各泊位外侧水域允许通行的最大船数（靠离泊状态残余容量）N_b^{outer}</summary>
        public int[] berth_areaCap;

        /// <summary>内锚地允许停泊的最大船数 N^{inP}</summary>
        public int inP_cap;

        /// <summary>船舶集合</summary>
        public List<cVessel> m_Vessels = new();

        /// <summary>泊位数量</summary>
        public int BerthCount => berth_distance?.Length ?? 0;
    }
}