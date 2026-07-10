# 港口多档靠泊综合调度模型 (基于状态扩展时空网络)

## 一、 网络构建 (状态扩展拓扑)

### 1. 底层物理与状态节点集合 (State-Space Nodes)

将原有的多档靠泊层节点进行“状态裂变”。对于泊位 $b$ 的每一个物理档位 $i \in \{1, 2, \dots, N_b^{inner}\}$（其中 1 表示最内侧， $N_b^{inner}$ 表示最外侧），拆分为两个独立的状态节点：

- $w_{b,i}$: **等待档位点 (Wait Node)**。船舶物理停靠在此档位，但不占用岸桥资源。
- $s_{b,i}$: **服务档位点 (Service Node)**。船舶物理停靠在此档位，且正在进行装卸作业（占用岸桥）。

完整的空间节点集合 $N$ 包含：港外交叉口 $c^{outP}$、航道元胞 $C^{way}$、港内交叉口 $c^{inP}$、操纵水域 $C^{area}$，以及所有的等待档位点 $w_{b,i}$ 和 服务档位点 $s_{b,i}$。

### 2. 标准化时空弧集合 ($\Delta t = 1$ 核心架构)

为了极大简化编程代码，规避不同船舶异构长弧带来的维度灾难，泊位内部的所有状态转移弧，时间跨度**严格设为** $\Delta t = 1$。船舶 $k$ 的可行时空有向弧集合记为 $E^k$。

- **档位物理切换弧 (Shifting Arcs)** (仅限等待点之间，防止瞬间穿墙)：
  - 向内挤入：$(w_{b, i+1}, t) \rightarrow (w_{b, i}, t+1)$
  - 向外驶出：$(w_{b, i}, t) \rightarrow (w_{b, i+1}, t+1)$
- **同档位状态流转弧 (State Transition Arcs)** (在第 $i$ 档位内部的状态机)：
  - **干等 (Wait)**：$(w_{b, i}, t) \rightarrow (w_{b, i}, t+1)$
  - **开始作业 (Start Work)**：$(w_{b, i}, t) \rightarrow (s_{b, i}, t+1)$ *(此弧用于触发开始变量)*
  - **持续作业 (Working)**：$(s_{b, i}, t) \rightarrow (s_{b, i}, t+1)$
  - **作业结束转等待 (Finish Work)**：$(s_{b, i}, t) \rightarrow (w_{b, i}, t+1)$
- **通航与靠离泊跨越弧 (Sailing & Ready Arcs)** (为保证水域容量衰减逻辑准确性，保留准备时间长弧)：
  - **进港靠泊准备**：$(c(b)^{area}, t) \rightarrow (w_{b, N_b^{inner}}, t + t_k^{ready})$
  - **出港离泊准备**：$(w_{b, N_b^{inner}}, t) \rightarrow (c(b)^{area}, t + t_k^{ready})$
  - **航道运行弧**：时间跨度由船速 $s_k$ 决定，$\Delta t(s_k) \ge 1$。

## 二、 数学模型 (MILP)

### (一) 集合、索引与参数

**1. 基础集合与索引**

- $K$: 船舶集合，索引为 $k \in K$。
- $B$: 泊位集合，索引为 $b \in B$。
- $\Gamma$: 离散时间步集合，$\Gamma = \{1, 2, \dots, T\}$，索引为 $\tau$。
- $V^k$: 船舶 $k$ 的时空节点集合，由虚拟起点 $O_k$、虚拟终点 $D_k$ 及普通节点 $(n, \tau)$ 组成。
- $A_{in}(c, \tau) / A_{out}(c, \tau)$: 在时间步 $\tau$，跨越航道截面 $(c, c+1)$ 的进港/出港活跃航行弧集合。
- $\Omega(n, \tau)$: 处于时间步 $\tau$ 且占用空间节点 $n$ 的所有活跃弧的集合。
- $\Omega(c(b), \tau)_{ready}$: 处于时间步 $\tau$ 且属于泊位 $b$ 靠离泊准备状态的所有活跃跨越弧集合。

**2. 核心参数**

- $c_e$: 跨越时空弧 $e$ 所需的时间成本。
- $l_k$: 船舶 $k$ 的物理长度。
- $t_k^{work}$: 船舶 $k$ 在装卸节点必须占用的持续时间步数。
- $t_k^{ready}$: 船舶 $k$ 靠泊或离泊时，必须连续占用外侧水域的准备时间步数。
- $N^{inP}$: 港内锚地的最大容纳船舶数量。
- $N_{c(b)}$: 泊位 $b$ 关联的操纵水域元胞 $c(b)$ 的标准容量。
- $N_b^{outer}$: 泊位 $b$ 处于靠离泊状态时，水域元胞 $c(b)$ 的残余容量。

### (二) 决策变量

**1. 基础网络流变量**

- $y_e^k \in \{0, 1\}$: 若船舶 $k$ 选择驶经时空有向弧 $e \in E^k$，则为 1，否则为 0。

**2. 状态映射辅助变量 (由网络流严密线性表出)** 基于状态扩展网络，我们解耦物理空间占用与资源占用：

- **物理档位占用** $Z_{b, i, \tau}^k \in \{0, 1\}$： (船在等待点或服务点，均占用物理空间，嵌套阻塞绝对有效)

  $$Z_{b, i, \tau}^k = \sum_{e \in \Omega(w_{b,i}, \tau)} y_e^k + \sum_{e \in \Omega(s_{b,i}, \tau)} y_e^k$$

- **岸桥资源占用** $Z_{s_b, \tau}^k \in \{0, 1\}$： (只有在服务档位点，才占用岸桥资源)

  $$Z_{s_b, \tau}^k = \sum_{i=1}^{N_b^{inner}} \sum_{e \in \Omega(s_{b,i}, \tau)} y_e^k$$

- **靠离泊准备占用** $R_{b, \tau}^k \in \{0, 1\}$：

  $$R_{b, \tau}^k = \sum_{e \in \Omega(c(b), \tau)_{ready}} y_e^k$$

**3. 事件起始指示变量**

- **作业开始指示** $S_{b, \tau}^{k, work} \in \{0, 1\}$： (严格对应从 Wait 进入 Service 的特定流转弧)

  $$S_{b, \tau}^{k, work} = \sum_{i=1}^{N_b^{inner}} y_{\left( (w_{b,i}, \tau-1) \rightarrow (s_{b,i}, \tau) \right)}^k$$

- $S_{b, \tau}^{k, ready\_in} \in \{0, 1\}$: 船舶 $k$ 在 $\tau$ 时刻于泊位 $b$ 开始靠泊准备（进港）。

- $S_{b, \tau}^{k, ready\_out} \in \{0, 1\}$: 船舶 $k$ 在 $\tau$ 时刻于泊位 $b$ 开始离泊准备（出港）。

### (三) 数学公式系统

**1. 目标函数** 最小化所有船舶的总周转时间：

$$\min \sum_{k \in K} \sum_{e \in E^k} c_e y_e^k$$

**2. 网络流守恒约束** 保证时空轨迹连续不断开：

$$\sum_{e \in \delta^+(v)} y_e^k - \sum_{e \in \delta^-(v)} y_e^k = \begin{cases} 1, & v = O_k \\ -1, & v = D_k \\ 0, & \forall v \in V^k \setminus \{O_k, D_k\} \end{cases} \quad \forall k \in K$$

**3. 变速单向航道排他与安全截面约束** 进出活跃弧总和受限：

$$\sum_{k \in K} \sum_{e \in A_{in}(c, \tau)} y_e^k + \sum_{k \in K} \sum_{e \in A_{out}(c, \tau)} y_e^k \le 1, \quad \forall c \in \{1, \dots, n^{way}-1\}, \tau \in \Gamma$$

**4. 港内锚地容量约束**

$$\sum_{k \in K} Z_{c^{inP}, \tau}^k \le N^{inP}, \quad \forall \tau \in \Gamma$$

**5. 泊位操纵水域动态冲突约束** 水域容量随准备作业的发生而动态衰减：

$$\sum_{k \in K} Z_{c(b), \tau}^k \le N_{c(b)} - \left( N_{c(b)} - N_b^{outer} \right) \sum_{k \in K} R_{b, \tau}^k, \quad \forall b \in B, \tau \in \Gamma$$

**6. 多档靠泊嵌套与安全约束** 内侧必须有船，且内侧船长 $\ge$ 外侧船长（由于 $Z_{b, i, \tau}^k$ 包含了等待与服务，天然防止物理穿墙）：

$$\sum_{k \in K} Z_{b, i+1, \tau}^k \le \sum_{k \in K} Z_{b, i, \tau}^k, \quad \forall b \in B, i \in \{1, \dots, N_b^{inner}-1\}, \tau \in \Gamma$$

$$\sum_{k \in K} l_k Z_{b, i, \tau}^k \ge \sum_{k \in K} l_k Z_{b, i+1, \tau}^k, \quad \forall b \in B, i \in \{1, \dots, N_b^{inner}-1\}, \tau \in \Gamma$$

**7. 泊位级“作业-操纵”严格互斥与岸桥独占约束 (Safety & Resource Constraint)** 确保同一时间、同一泊位上，靠离泊操作与装卸作业绝不重叠，锁定安全规程并实现岸桥独占：

$$\sum_{k \in K} Z_{s_b, \tau}^k + \sum_{k \in K} R_{b, \tau}^k \le 1, \quad \forall b \in B, \tau \in \Gamma$$

**8. 事件唯一性约束** 每艘船必须且只能完成一次进港准备、一次装卸、一次出港准备：

$$\sum_{b \in B} \sum_{\tau=1}^{T - t_k^{ready} + 1} S_{b, \tau}^{k, ready\_in} = 1, \quad \forall k \in K$$

$$\sum_{b \in B} \sum_{\tau=1}^{T - t_k^{work} + 1} S_{b, \tau}^{k, work} = 1, \quad \forall k \in K$$

$$\sum_{b \in B} \sum_{\tau=1}^{T - t_k^{ready} + 1} S_{b, \tau}^{k, ready\_out} = 1, \quad \forall k \in K$$

**9. 动作连续性与时长强制约束** 通过代数方程结合标准化 $\Delta t=1$ 网格，强制要求一旦触发开始动作，必须连续占用规定时长的相应状态节点。

- **装卸作业连续占用 (服务档位机约束)：**

  $$Z_{s_b, \tau'}^k \ge S_{b, \tau}^{k, work}, \quad \forall k \in K, b \in B, \tau \in \Gamma, \tau' \in \{\tau, \dots, \tau + t_k^{work} - 1\}$$

  $$\sum_{b \in B} \sum_{\tau \in \Gamma} Z_{s_b, \tau}^k = t_k^{work}, \quad \forall k \in K$$

- **靠离泊准备连续占用：**

  $$R_{b, \tau'}^k \ge S_{b, \tau}^{k, ready\_in}, \quad \forall k \in K, b \in B, \tau \in \Gamma, \tau' \in \{\tau, \dots, \tau + t_k^{ready} - 1\}$$

  $$R_{b, \tau'}^k \ge S_{b, \tau}^{k, ready\_out}, \quad \forall k \in K, b \in B, \tau \in \Gamma, \tau' \in \{\tau, \dots, \tau + t_k^{ready} - 1\}$$

  $$\sum_{b \in B} \sum_{\tau \in \Gamma} R_{b, \tau}^k = 2 \cdot t_k^{ready}, \quad \forall k \in K$$

**10. 严格工艺顺序逻辑约束** 进港准备 $\rightarrow$ 装卸 $\rightarrow$ 出港准备，严格避免时序倒错：

- **装卸必须在进港准备结束之后开始：**

  $$\sum_{b \in B} \sum_{\tau \in \Gamma} \tau \cdot S_{b, \tau}^{k, work} \ge \sum_{b \in B} \sum_{\tau \in \Gamma} \tau \cdot S_{b, \tau}^{k, ready\_in} + t_k^{ready}, \quad \forall k \in K$$

- **出港准备必须在装卸结束之后开始：**

  $$\sum_{b \in B} \sum_{\tau \in \Gamma} \tau \cdot S_{b, \tau}^{k, ready\_out} \ge \sum_{b \in B} \sum_{\tau \in \Gamma} \tau \cdot S_{b, \tau}^{k, work} + t_k^{work}, \quad \forall k \in K$$

**11. 变量定义域约束**

$$y_e^k \in \{0, 1\}, \quad \forall k \in K, e \in E^k$$

$$S_{b, \tau}^{k, ready\_in}, S_{b, \tau}^{k, work}, S_{b, \tau}^{k, ready\_out} \in \{0, 1\}, \quad \forall k \in K, b \in B, \tau \in \Gamma$$
