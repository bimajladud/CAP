# 第一部分：问题描述与分层资源网络构建

## 一、 问题描述

本文研究一个由港外锚地（Outer Anchorage，OA）、单向航道（One-way Channel，OWC）、港内锚地（Inner Anchorage，IA）以及支持多档靠泊（Multi-mooring）的离散泊位组成的综合港口调度问题。

设港口共有 $N^B$ 个泊位，每个泊位 $b$ 最多允许 $N_b^{inner}$ 艘船舶同时并靠。港口共有 $N^V$（即集合 $K$ 的基数）艘船舶需要完成进港、装卸及离港全过程。对于每艘船舶 $k \in K$，已知其到港时间 $\tau_k^{outer}$、船长 $l_k$、准备靠/离泊时间 $t_k^{ready}$、装卸时间 $t_k^{work}$ 以及允许的航行速度 $s \in S$ 等基本信息。

每艘船舶均按照如下流程完成作业：

$$\text{港外锚地 (OA)} \rightarrow \text{单向航道 (OWC)} \rightarrow \text{港内锚地 (IA)} \rightarrow \text{泊位外侧水域} \rightarrow \text{多档靠泊泊位} \rightarrow \text{装卸作业} \rightarrow \text{泊位外侧水域} \rightarrow \text{港内锚地 (IA)} \rightarrow \text{单向航道 (OWC)} \rightarrow \text{港外锚地 (OA)}$$

整个过程中需要同时满足以下资源约束：

1. **单向航道约束**：单向航道任一时刻仅允许单方向航行，相邻两艘船舶必须保持最小安全间距。由于船舶允许以不同速度 $s \in S$ 航行，其跨越相邻航道单元的时间步是可变的。
2. **港内锚地约束**：港内锚地容量有限，任一时刻停留船舶数量不能超过其最大容量 $N^{inP}$。
3. **操纵水域约束**：船舶靠泊或离泊过程中，需要占用泊位外侧操纵水域，不同船舶需竞争有限的操纵水域资源。
4. **嵌套阻塞与安全约束**：每个泊位支持多档靠泊，但内侧船舶只有在所有外侧船舶离开后才能离泊，形成典型的嵌套阻塞（Nested Blocking）关系。同时，为保证安全靠泊，内侧船舶长度不得小于外侧船舶。
5. **岸桥资源约束**：每个泊位仅配置一台岸桥，所有靠泊船舶共享该岸桥资源。

本研究的目标是在统一框架下同时优化所有资源的调度过程，以最小化港口整体运行成本（或船舶总周转时间）。

## 二、 分层资源网络构建

本文并不直接对时间进行离散，而是首先对港口中的关键物理资源进行离散化，进一步构建统一的资源网络：

1. **交叉口节点（Junction Nodes）**：包括港外交叉口（$c^{outP}$）和港内交叉口（$c^{inP}$），分别表示船舶进入港口、离开港口以及航道与泊位区域之间的连接位置。
2. **航道节点（Channel Nodes）**：将长度为 $d^{way}$ 的单向航道按照固定长度 $\Delta^{way}$ 进行离散，其中 $\Delta^{way}$ 等于两艘连续航行船舶所需保持的最小安全距离。航道元胞集合记为 $C^{way}$，元胞总数 $n^{way} = \lceil d^{way}/\Delta^{way} \rceil$。由于单位元胞长度即为安全间距，任意时步下单个元胞断面处的通行容量受到严格限制。
3. **泊位外侧水域节点（Water Nodes）**：对于每个泊位，在泊位外侧操纵水域建立若干水域节点，集合记为 $C^{area}$，用于描述船舶靠泊、离泊过程中对操纵水域资源的占用。
4. **多档靠泊节点（Mooring Layer Nodes）**：对于泊位 $b \in B$，构建 $\beta_b = \{1, \dots, N_b^{inner}\}$ 个有序的靠泊层节点（1 表示最内侧靠岸档，数字越大越靠外）。网络结构拓扑表示为：$\text{水域节点} \rightarrow \text{第 } N_b^{inner} \text{ 档} \rightarrow \dots \rightarrow \text{第 1 档} \rightarrow \text{装卸节点}$。船舶靠泊需依次经过各档位，离泊时反向离开。
5. **装卸节点（Service Nodes）**：每个泊位设置唯一的装卸节点，所有停靠于同一泊位的船舶均需经过对应装卸节点完成作业，用以刻画岸桥资源竞争。

## 三、 路径表示

在上述空间离散元胞集合 $C = C^{way} \cup C^{berth} \cup C^{area} \cup \{c^{outP}, c^{inP}\}$ 的基础上，引入单位时间步 $\Delta^T$ 扩展至全周期 $T$，构建时空网络。

一艘船舶 $k$ 的一条完整运行过程对应一条时空路径 $p \in P_k$。一条典型路径表示为：

$$\text{港外交叉口} \rightarrow \text{若干航道节点} \rightarrow \text{港内交叉口} \rightarrow \text{若干水域节点} \rightarrow \text{若干靠泊层节点} \rightarrow \text{装卸节点} \rightarrow \text{若干靠泊层节点} \rightarrow \text{若干水域节点} \rightarrow \text{港内交叉口} \rightarrow \text{若干航道节点} \rightarrow \text{港外交叉口}$$

针对不同船舶速度 $s \in S$、不同档位及等待策略，可对应生成不同的可行路径。港口综合调度问题统一转化为基于路径决策变量 $x_p^k$ 的时空网络路径选择问题。

# 第二部分：基于路径变量的列生成数学模型

## 一、 集合与索引

- $K$: 船舶集合，索引为 $k$。
- $\Gamma$: 离散时间步集合，$\Gamma = \{1, 2, \dots, T\}$，索引为 $\tau$。
- $B$: 泊位集合，索引为 $b$。
- $C^{way}$: 单向航道元胞集合，索引为 $c$（$c = 1, \dots, n^{way}$）。
- $C^{area}$: 泊位外侧操纵水域元胞集合，索引为 $c$。
- $P_k$: 船舶 $k$ 的可行时空路径集合，索引为 $p$。
- $A_{in}(c, \tau) / A_{out}(c, \tau)$: 在时间步 $\tau$，跨越单向航道相邻截面 $(c, c+1)$ 的所有进港/出港活跃航行弧（Active Arcs）集合。若一条时空弧 $a$ 的起点时间 $\tau_{start} \le \tau$ 且终点时间 $\tau_{end} > \tau$，则该弧在时刻 $\tau$ 处于活跃状态。

## 二、 模型参数

- $w_p^k$: 船舶 $k$ 选择路径 $p$ 的总周转时间（即路径权重值）。
- $l_k$: 船舶 $k$ 的物理船长。
- $t_k^{work}$: 船舶 $k$ 在装卸节点所需的作业持续时间步数。
- $t_k^{ready}$: 船舶 $k$ 靠泊或离泊时占用外侧水域所需的准备时间步数。
- $N^{inP}$: 港内锚地（$c^{inP}$）的最大容纳船舶数量。
- $N_c$: 元胞 $c \in C$ 的标准静态容量上限。
- $N_b^{outer}$: 当泊位 $b$ 有任意船舶处于靠离泊准备状态时，其外侧关联操纵水域元胞的残余通行容量上限。
- $\xi_{p, a}$: 0-1 参数，若路径 $p$ 包含时空网络中的有向弧 $a$，则为 1；否则为 0。
- $\delta_p^{(c^{inP}, \tau)}$: 0-1 参数，若路径 $p$ 在 $\tau$ 时刻占用港内锚地元胞 $c^{inP}$，则为 1；否则为 0。
- $\delta_p^{(c, \tau), travel}$: 0-1 参数，若路径 $p$ 在 $\tau$ 时刻在水域元胞 $c \in C^{area}$ 内进行通航或等待，则为 1；否则为 0。
- $\delta_p^{(b, \tau), ready}$: 0-1 参数，若路径 $p$ 在 $\tau$ 时刻在泊位 $b$ 进行靠泊或离泊准备动作（占用 $t_k^{ready}$），则为 1；否则为 0。
- $\delta_p^{(b, i, \tau)}$: 0-1 参数，若路径 $p$ 在 $\tau$ 时刻占用泊位 $b$ 的第 $i$ 档靠泊层节点，则为 1；否则为 0。
- $\delta_p^{(b, \tau), work}$: 0-1 参数，若路径 $p$ 在 $\tau$ 时刻在泊位 $b$ 的装卸节点进行装卸作业（占用 $t_k^{work}$），则为 1；否则为 0。

## 三、 决策变量

- $x_p^k \in \{0, 1\}$: 路径选择变量。若船舶 $k$ 最终执行时空路径 $p$，则为 1；否则为 0。

## 四、 数学公式系统

### 目标函数

$$\min \sum_{k \in K} \sum_{p \in P_k} w_p^k x_p^k$$

### 约束条件

#### 1. 唯一路径选择约束

$$\sum_{p \in P_k} x_p^k = 1, \quad \forall k \in K$$

#### 2. 变速单向航道排他与安全截面约束（Active Arc Covering）

由于允许船速不同，船舶越过相邻元胞断面 $(c, c+1)$ 所需的时间步长发生变动。采用**活跃弧截面法**，限定在任意时刻 $\tau$，通过该断面的进港活跃流与出港活跃流之和不得超过元胞断面容量（即1）。该约束在不引入全局方向决策变量的前提下，完美解决了变速条件下的对开碰撞（幽灵擦肩）与同向追随安全问题：

$$\sum_{k \in K} \sum_{p \in P_k} \sum_{a \in A_{in}(c, \tau)} \xi_{p, a} x_p^k + \sum_{k \in K} \sum_{p \in P_k} \sum_{a \in A_{out}(c, \tau)} \xi_{p, a} x_p^k \le 1, \quad \forall c \in \{1, \dots, n^{way}-1\}, \tau \in \Gamma$$

#### 3. 港内锚地容量约束

$$\sum_{k \in K} \sum_{p \in P_k} \delta_p^{(c^{inP}, \tau)} x_p^k \le N^{inP}, \quad \forall \tau \in \Gamma$$

#### 4. 泊位外侧操纵水域动态冲突约束

当泊位 $b$ 有船舶正在进行靠离泊作业（即 $\sum \delta_p^{(b, \tau), ready} x_p^k = 1$）时，与其关联的外侧操纵水域元胞 $c(b) \in C^{area}$ 的通行容量从原始上限 $N_{c(b)}$ 动态削减至残余容量 $N_b^{outer}$：

$$\sum_{k \in K} \sum_{p \in P_k} \delta_p^{(c(b), \tau), travel} x_p^k \le N_{c(b)} - \left( N_{c(b)} - N_b^{outer} \right) \sum_{k \in K} \sum_{p \in P_k} \delta_p^{(b, \tau), ready} x_p^k, \quad \forall b \in B, \tau \in \Gamma$$

#### 5. 多档靠泊层嵌套占位约束

拓扑结构自然限制了进出顺序，而在同一冻结时步 $\tau$ 下，外侧靠泊层节点（$i+1$）被占用的前提是其相邻的内侧靠泊层节点（$i$）必须已被占用：

$$\sum_{k \in K} \sum_{p \in P_k} \delta_p^{(b, i+1, \tau)} x_p^k \le \sum_{k \in K} \sum_{p \in P_k} \delta_p^{(b, i, \tau)} x_p^k, \quad \forall b \in B, i \in \{1, \dots, N_b^{inner}-1\}, \tau \in \Gamma$$

#### 6. 多档靠泊船长安全限制约束

为确保靠泊稳性与系泊安全，在外侧档位（$i+1$）有船停靠时，内侧档位（$i$）所停靠的船舶物理长度必须大于或等于外侧船舶长度；若外侧无船，该约束自动放空：

$$\sum_{k \in K} \sum_{p \in P_k} l_k \delta_p^{(b, i, \tau)} x_p^k \ge \sum_{k \in K} \sum_{p \in P_k} l_k \delta_p^{(b, i+1, \tau)} x_p^k, \quad \forall b \in B, i \in \{1, \dots, N_b^{inner}-1\}, \tau \in \Gamma$$

#### 7. 泊位岸桥服务节点独占约束

所有停靠于同一泊位 $b$ 的不同档位船舶共享唯一的装卸节点（岸桥资源），在任一时间步 $\tau$ 内最多只能有一艘船执行装卸作业：

$$\sum_{k \in K} \sum_{p \in P_k} \delta_p^{(b, \tau), work} x_p^k \le 1, \quad \forall b \in B, \tau \in \Gamma$$

#### 8. 变量定义域

$$x_p^k \in \{0, 1\}, \quad \forall k \in K, p \in P_k$$