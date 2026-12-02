# 角色技能 Timeline 与 Effect 配置设计说明

更新：2026-12-02。本文面向策划与程序，整理当前角色技能制作链路、Unity Timeline 模板、`EffectConfig` 存储方式，以及后续技能等级 Excel 的接入方案。

> 文档状态：**设计说明，尚未实施本轮计划中的编辑器改造。**
>
> 本文中使用以下标记：
>
> - **【当前已实现】**：可以在当前项目中找到对应代码、资产或菜单。
> - **【计划中】**：本轮讨论已经确定方向，但代码和工具尚未交付。
> - **【待确认】**：现有事实源不足，实施时仍需确定名称、路径或行为。

## 1. 本次讨论确定了什么

本次没有修改运行时代码、资源或 Excel。讨论确定的是下一阶段角色技能制作系统的职责边界和实施方向。

### 1.1 核心结论

| 主题 | 已确定的方向 |
| --- | --- |
| 制作入口 | 角色是统筹入口，具体技能是最小制作单位 |
| 时间轴 | 接入 Unity 自带 Timeline，不自研时间轴，不引入 Flux / Slate |
| 技能逻辑 | `SkillConfig` 与 `EffectConfig` 决定技能做什么 |
| 技能表现 | `BattleSequenceDefinition` 与 Timeline 决定技能怎么演 |
| 战斗结算 | `BattleFlow` 先完成逻辑结算，Timeline 不重新计算伤害、治疗或 Buff |
| 结果展示 | Timeline 的命中标记在指定时间展示已经结算的结果 |
| Effect 存储 | Effect 继续以内嵌序列化数据存放在 `SkillConfig.effectConfigs`，不为每个 Effect 创建独立 SO |
| Effect 身份 | 长期关联计划使用稳定的 `effectKey`，不继续依赖 List 下标 |
| 等级数值 | Unity 定义 Effect 结构；计划中的技能 Excel 定义 Effect 各等级数值 |
| 技能模板 | 普通技能从标准 Timeline 骨架创建具体技能副本，复杂技能使用专属 Timeline |
| 预览 | 计划使用真实角色、真实技能、真实 Effect 和隔离逻辑沙盒进行预览 |

### 1.2 不在本轮文档中宣称已经实现的内容

以下能力仍是**【计划中】**，不能按本文当作当前可用功能操作：

- 角色战斗工作台。
- Effect 类型化卡片编辑器。
- 从模板自动创建具体技能 Timeline 副本的向导。
- 使用真实 `SkillConfig` 的完整逻辑沙盒预览。
- 使用 `effectKey` 的 Timeline 命中 Marker。
- 独立的《技能与天赋配置》Excel。
- Effect 逐等级精确数值表。
- 技能成长运行时目录。
- 技能结构同步到 Excel 的按钮。
- 全角色技能完成度矩阵和批量冒烟预览。

## 2. 涉及文件与当前职责

### 2.1 运行时代码

| 文件 | 当前职责 | 本轮计划 |
| --- | --- | --- |
| `Assets/Scripts/GamePlay/Battle/InBattle/Data/SkillConfig.cs` | 保存技能 ID、名称、类型、元素、资源消耗、目标规则和 `effectConfigs` | 继续作为技能逻辑定义，不复制出第二套技能定义 |
| `Assets/Scripts/GamePlay/Battle/InBattle/Data/EffectConfig.cs` | 定义一个技能效果的数据结构 | 保留内嵌结构，后续由类型化编辑界面编辑 |
| `Assets/Scripts/GamePlay/Battle/InBattle/Presentation/BattleSequenceDefinition.cs` | 保存 Timeline、表现模板、动画驱动、位移、投射物、舞台和安全参数 | 继续作为技能表现入口 |
| `Assets/Scripts/GamePlay/Battle/InBattle/Presentation/BattleImpactMarker.cs` | 通过结算记录索引或 Effect 列表序号选择要展示的结果 | 计划增加稳定 `effectKey` 关联，并保留旧数据迁移路径 |
| `Assets/Scripts/GamePlay/Battle/InBattle/Presentation/BattleActorPresentation.cs` | 保存 Animator、攻击/受击挂点及 `skillId → Sequence` 角色覆盖 | 保留运行时表现连接；映射是否迁移到独立角色表现档案【待确认】 |
| `Assets/Scripts/GamePlay/Character/Progression/Common/CharacterSkillCalculator.cs` | 按当前技能等级计算 Effect 线性成长系数 | 后续逐等级精确数值方案将替代或兼容当前线性方案【计划中】 |
| `Assets/Scripts/GamePlay/Character/Progression/Common/BattleCharacterSnapshot.cs` | 根据玩家养成数据生成战斗使用的运行时技能副本 | 后续从技能等级数据中解析运行时 Effect 数值【计划中】 |

### 2.2 编辑器与 Excel 代码

| 文件 | 当前职责 | 本轮计划 |
| --- | --- | --- |
| `Assets/Editor/BattleSkillAuthoring.cs` | 提供 Sequence Inspector、角色表现 Inspector 和 Skill Studio | 后续由角色技能统一入口连接真实角色、技能和预览 |
| `Assets/Editor/BattleConfigImport/ContentConfigTableAdapter.cs` | 当前内容登记工作簿的导入、导出、校验与 SO 更新 | 当前技能表只登记技能身份；技能逐级数值工作簿尚未实现 |
| `Assets/Editor/BattleConfigImport/GrowthConfigTables.cs` | 当前成长表及 `SkillEffectGrowth` 的导入和校验 | 当前线性 Effect 成长后续需要迁移到独立技能等级配置【计划中】 |

### 2.3 现有说明文档

- `Docs/BattleSkillConfigurationGuide.md`：当前技能表现模板、挂点、Animator、绑定、Marker 和验证入口的操作说明。
- `Docs/BattleSkillPresentationPlan.md`：技能表现系统的现有架构审查和实施设计。
- `Docs/BattleSkillImplementationReport.md`：已经交付的技能表现能力及验证范围。

## 3. 行为前后对比

下表中的“计划行为”尚未实现。

| 方面 | 当前行为 | 计划行为 |
| --- | --- | --- |
| 制作入口 | 分别打开 `SkillConfig`、角色 Prefab、Sequence、Timeline 和 Skill Studio | 从角色工作台选择角色，再进入具体技能 |
| Skill Studio 数据 | 使用临时构造的单伤害或单治疗测试技能 | 使用真实 `UnitConfig`、`SkillConfig` 和 Effect 列表 |
| Effect 编辑 | `SkillConfig.effectConfigs` 是普通 List，所有字段一起显示 | 按 Effect 类型显示相关字段的卡片编辑界面 |
| Effect 身份 | 成长使用 `key`，Timeline Marker 主要使用索引或 Effect 序号 | 成长、Timeline 和日志统一使用稳定 `effectKey` |
| 技能等级成长 | `SkillEffectGrowth` 使用每级线性增量和一次升阶加成 | 技能 Excel 保存每个参数各等级的明确数值 |
| Timeline 创建 | 手工创建或复制现有 Sequence / Timeline 样例 | 从标准骨架生成具体技能的 Timeline 副本 |
| Timeline 绑定 | 通过角色 Prefab 或 Coordinator 的技能映射绑定 Sequence | 工作台集中展示绑定并完成检查；实际存储位置【待确认】 |
| 动态目标 | 现有表现系统根据战斗记录和模板处理目标 | 计划通过明确的技能播放上下文统一提供施法者、主目标和目标集合 |
| 预览验证 | 可预览表现模板，但不是完整真实技能逻辑 | 独立逻辑沙盒结算真实技能，再播放真实结算记录 |
| 配置检查 | 分散在 Inspector、导入校验和现有验证菜单中 | 工作台显示角色、技能、Effect、成长和 Timeline 的统一状态 |

## 4. 通用模板、模板副本和专属 Timeline

### 4.1 三个概念的区别

| 概念 | 含义 | 是否给具体技能独立修改 |
| --- | --- | --- |
| 通用模板 | 一份标准 Timeline 骨架，包含推荐轨道、阶段和命中占位 | 否；它是创建起点 |
| 模板副本 | 从通用模板复制出来、归某个具体技能使用的 Timeline | 是 |
| 专属 Timeline | 不依赖普通模板结构，为复杂技能单独制作的 Timeline | 是 |

通用模板不是“所有角色共用同一条写死动画的 Timeline”。它主要解决以下问题：

- 新技能不需要重复建立相同轨道。
- 轨道命名和基本阶段保持一致。
- 默认包含命中、返回和恢复等必要节点。
- 降低遗漏相机恢复、角色归位或显隐恢复的风险。

玩家角色的普攻和战技默认更适合使用**模板副本**。不同角色的 AnimationClip 长度、命中帧和动作节奏不同，强行共享同一条 Timeline 会产生大量特殊参数。

### 4.2 当前五种表现类别

`BattleSequenceDefinition` 当前定义了五种 `BattleSkillTemplate`。`InPlace` 是旧资产默认兼容类型，另外四种用于主要技能表现形式。

| Template | 使用场景 | 当前需要重点配置 |
| --- | --- | --- |
| `InPlace` | 原地挥砍、原地范围攻击、旧技能兼容 | Timeline 或 Animator 攻击状态 |
| `MeleeApproach` | 走过去攻击、冲刺或近战接近 | `MeleeStand`、`Stand Offset`、`Approach`、`Returning`、`Return Mode` |
| `Ranged` | 弓箭、法球、子弹或原地射击 | `Cast`、`Hit`、`Projectile` 和命中事件 |
| `Support` | 治疗、护盾、增益、自我强化 | 生效事件、`Impact Prefab`、`Impact Anchor` 和我方显示策略 |
| `Staged` | 固定距离演出、特殊战技、独立布景 | `Stage Space`、演出原点、参与者位置或 `Stage Prefab` |

模板按技能选择，不按整个角色选择。同一角色可以使用：

```text
普攻      → MeleeApproach
战技      → Support
终结技    → Staged
追加攻击  → InPlace
```

### 4.3 【当前已实现】样例的使用方式

1. 需要补齐模板样例时，使用菜单 `Tools > Battle > Presentation > Create Skill Template Samples`。
2. 在 `Assets/Config/Battle/Presentation/Skills/` 选择样例 Sequence，例如 `MeleeApproach.asset`。
3. 在 Inspector 点击“打开技能表现预览”，或使用 `Tools > Battle > Presentation > Skill Studio`。
4. 配置攻击者和目标 Prefab。
5. 点击“重播”查看接近、攻击、受击和返回。
6. 使用“暂停／继续”、单帧或指定时间检查关键时刻。

当前 Skill Studio 使用隔离测试模型和假战斗数据，不读取或写入玩家进度。它仍不等于计划中的真实技能逻辑预览。

### 4.4 【计划中】从模板制作具体技能

计划中的操作顺序如下，具体菜单和按钮名称尚未实现，统一标记【待确认】：

1. 在角色工作台【待确认】选择 `UnitConfig`。
2. 从角色技能列表选择真实 `SkillConfig`。
3. 选择表现类别：`InPlace`、`MeleeApproach`、`Ranged`、`Support` 或 `Staged`。
4. 创建该技能的 Sequence 和 Timeline 副本。
5. 将 Timeline 绑定到 Sequence。
6. 使用真实角色 Prefab 建立 Caster 动态绑定。
7. 替换模板中的攻击、施法、接近和返回 AnimationClip。
8. 根据技能真实 Effect 绑定命中占位点。
9. 调整角色整体位移、相机、目标受击、音效和显隐时序。
10. 使用真实技能沙盒预览。
11. 通过完整性检查后保存资产。

模板资产的最终目录、生成资产的命名规则和创建按钮名称均为【待确认】。

## 5. 五类模板的制作意图

以下时间只用于说明结构，不是当前项目中的固定默认值。具体技能时间由对应 AnimationClip 和 Timeline 决定。

### 5.1 `MeleeApproach`：接近攻击

典型阶段：

```text
常态位置
→ 播放接近动作并移动到 MainTarget.MeleeStand
→ 播放攻击动作
→ 命中点展示对应 Effect 结果
→ 目标播放受击反馈
→ 播放返回动作并回到原表现位置
→ 恢复相机和角色显示
```

当前最终攻击位置按以下数据计算：

```text
目标 MeleeStand
+ 挂点旋转 × Sequence.StandOffset
+ Sequence.StandEuler
```

`MeleeStand` 是目标提供给近战攻击者的稳定攻击参考点，不应跟着受击骨骼大幅晃动。

第一版继续遵循：

- Animator / Animation Track 负责身体动作。
- 表现根节点位移负责跨越战场的整体移动。
- 不让 Root Motion 与表现根节点同时写入整体位移。
- 逻辑槽位不因技能位移改变。

### 5.2 `Ranged`：远程攻击

典型阶段：

```text
施法者原地播放动作
→ 从 Caster.Cast 发射投射物或生成施法特效
→ 投射物到达 MainTarget.Hit
→ 展示对应 Effect 结果
→ 目标播放受击反馈
→ 恢复相机
```

当前 Sequence 已支持固定时间和固定速度两类投射物时间，并可选择是否跟随目标。命中仍然来自逻辑结算，不依赖投射物物理碰撞。

### 5.3 `Support`：对我方施加效果

典型阶段：

```text
保留施法者和相关我方目标
→ 播放施法动作
→ 在 Cast / Body / Foot 挂点播放特效
→ 展示治疗、护盾或 Buff Effect
→ 恢复常态镜头和显示状态
```

与对敌技能的主要区别是显示策略：对我方技能必须保留相关我方角色。当前 `Impact Prefab` 适合一次性生效反馈；持续 Buff 或护盾的长期视觉仍需要独立生命周期，当前未作为本次技能 Impact 的既有能力交付。

### 5.4 `InPlace`：原地技能

适用于攻击者不需要跨越战场的动作。角色保持常态表现位置，Timeline 或 Animator 播放身体动作，在命中点展示 Effect。

旧 Sequence 默认使用 `InPlace`，不会因为框架升级自动改成接近攻击。

### 5.5 `Staged`：固定演出

`Staged` 将原表现对象临时放入战场固定演出区域或隔离布景：

```text
逻辑槽位保持不变
→ 保存原表现位置、朝向和显示状态
→ Caster 放到 Stage.CasterPoint
→ Target 放到 Stage.TargetPoint
→ 播放专属 Timeline
→ 恢复原战场表现状态
```

当前 `BattleStagePoseTrack` 可以在舞台空间驱动 Caster 或 MainTarget 的位姿。使用该轨道时，不应再用身体 Animation Track 同时写入同一个整体根节点。

## 6. Effect 当前如何存储

### 6.1 【当前已实现】存储位置

`EffectConfig` 是普通的 `[Serializable]` 数据类。一个技能的 Effect 存储在同一个 `SkillConfig.asset` 内：

```text
SkillConfig.asset
└─ effectConfigs : List<EffectConfig>
   ├─ Effect 0
   ├─ Effect 1
   └─ Effect 2
```

Effect 当前不是独立 ScriptableObject。本文继续采用该方式，原因是 Effect 通常归属于一个具体技能，没有明确的跨技能共享需求。

### 6.2 当前字段

| 字段 | 当前含义 |
| --- | --- |
| `origin` | Effect 来源：主动技能、天赋或装备 |
| `key` | Effect 稳定标识；当前成长系统已使用它匹配成长条目 |
| `growsWithSkill` | 是否参与当前技能等级成长 |
| `attackGroup` | 规则上属于哪一次攻击；不等同于 Timeline 命中时间 |
| `deferSelfAdvance` | 自身行动提前是否延后到正常回合重排阶段处理 |
| `overrideTarget` | 是否覆盖技能总体目标设置 |
| `targetSide` | 覆盖后的目标阵营 |
| `effectType` | 伤害、治疗、护盾、Buff、回能、行动提前、驱散等效果类型 |
| `value` | Effect 的基础数值 |
| `scaleStat` | 使用攻击、生命、速度或防御作为缩放属性 |
| `target` | Effect 自身目标规则 |
| `buffId` | Buff 数字 ID；当前同时存在真实 `buff` 引用 |
| `buff` | `ApplyBuff` 使用的真实 `BuffConfig` 引用 |
| `stack` | 施加层数 |
| `buffValueMultiplier` | Buff 效果强度倍率 |

### 6.3 【计划中】Effect 卡片编辑

计划中的编辑器不改变 Effect 的底层存储方式，只改变作者看到和编辑它的方式。

例如 `Damage` 卡片只显示：

- `key`
- `value`
- `scaleStat`
- `attackGroup`
- 目标设置
- `growsWithSkill`

`ApplyBuff` 卡片则显示：

- `key`
- `buff`
- `stack`
- `buffValueMultiplier`
- 目标设置
- `growsWithSkill`

具体卡片布局、字段中文名和新增 Effect 的按钮名称为【待确认】。

## 7. Effect 与技能 Excel 如何关联

### 7.1 数据所有权

计划采用以下边界：

| 数据 | 正式来源 | 运行时用途 |
| --- | --- | --- |
| 技能 ID、名称和角色归属 | 角色与养成 Excel【计划中拆分】 | 建立角色与技能身份 |
| Effect 类型、目标和缩放属性 | Unity `SkillConfig.effectConfigs` | 定义技能规则结构 |
| Effect 稳定 Key | Unity `EffectConfig.key` | 连接成长、表现和日志 |
| Effect 各等级数值 | 技能与天赋 Excel【计划中】 | 按玩家技能等级解析参数 |
| 玩家当前技能等级 | 玩家 JSON | 选择本次使用的等级 |
| 命中展示时间 | Unity Timeline | 决定何时显示已经结算的结果 |

### 7.2 计划关联键

技能等级数值计划使用以下组合定位参数：

```text
skillId + effectKey + parameter
```

示例：

```text
3005 + yue.skill.main_damage + Value
3005 + yue.skill.splash_damage + Value
3005 + yue.skill.freeze + Chance
```

不能只使用 List 下标。插入或调整 Effect 顺序时，下标会变化；稳定 Key 不应变化。

### 7.3 Unity 先定义结构，Excel 后填写数值

计划中的完整顺序为：

1. 在 Unity 打开真实 `SkillConfig`。
2. 创建技能需要的 Effect。
3. 为每个 Effect 配置类型、目标、缩放属性、Buff 和稳定 `key`。
4. 标记哪些 Effect 需要技能等级成长。
5. 将 Effect 可成长参数同步到技能 Excel【工具尚未实现】。
6. 在 Excel 中填写每个等级的明确数值。
7. 导入后生成技能成长运行时数据【存储类型和资产路径待确认】。
8. 战斗创建角色快照时，根据玩家 JSON 中的技能等级解析最终 Effect 数值。
9. `BattleFlow` 使用解析后的运行时技能副本完成结算。

### 7.4 计划中的技能等级表示例

以下表格是数据关系示意，不是当前工作簿中已经存在的正式 Sheet。

| skillId | effectKey | parameter | Lv1 | Lv2 | Lv3 |
| ---: | --- | --- | ---: | ---: | ---: |
| 3005 | `yue.skill.main_damage` | `Value` | 0.75 | 0.83 | 0.91 |
| 3005 | `yue.skill.splash_damage` | `Value` | 0.30 | 0.34 | 0.38 |
| 3005 | `yue.skill.freeze` | `Chance` | 0.50 | 0.50 | 0.55 |

正式 Sheet 名、列名、最大等级和导入资产类型均为【待确认】。

### 7.5 固定 Effect 与成长 Effect

不是所有 Effect 都必须进入等级表。

| 类型 | 建议处理 |
| --- | --- |
| 固定驱散、固定回复战技点等 | `growsWithSkill = false`，使用 Unity 中的固定配置 |
| 伤害、治疗、护盾等需要成长的参数 | `growsWithSkill = true`，必须存在等级数值 |
| Buff 强度 | 当前线性系统通过 `buffValueMultiplier` 成长 |
| 概率、持续时间、削韧等 | 逐等级解析尚未实现；不能只新增 Excel 列而不补运行时代码 |

### 7.6 当前线性成长

【当前已实现】`CharacterSkillCalculator` 使用 `CharacterGrowthConfig.effectGrowth` 查找相同 `effectKey`，计算：

```text
成长系数 =
1
+ perSkillLevel ×（技能等级 - 1）
+ 满足 requiredRank 时的 rankBonus
```

随后：

- 普通 Effect 的 `value` 乘以该系数。
- `ApplyBuff` 的 `buffValueMultiplier` 乘以该系数。

当前系统只提供线性每级增长和一次升阶加成，不能表示任意逐级曲线。独立技能 Excel 方案属于后续替换或兼容计划。

## 8. Effect 与 Timeline 如何关联

### 8.1 【当前已实现】Marker 行为

当前 `BattleImpactMarker` 支持：

| Kind | 当前行为 |
| --- | --- |
| `LegacyIndex` | 使用旧 `effectIndex` / `healthEffectsOnly` 选择结算记录 |
| `ImpactGroup` | 使用 Effect 列表序号消费该 Effect 的全部目标记录 |
| `CueOnly` | 只播放表现，不重复应用数值 |
| `LaunchGroup` | 为指定 Effect 组发射弹体，到达后消费结果 |
| `FlushRemaining` | 展示尚未消费且未等待弹体的剩余结果 |

当前 `effectGroup` 是 `SkillConfig.effectConfigs` 的从 0 开始序号，不是稳定 Key。

### 8.2 【计划中】稳定 Key 关联

计划将具体技能 Timeline 的命中点关联到 Effect Key：

```text
命中点 A → yue.skill.main_damage
命中点 B → yue.skill.splash_damage
命中点 C → yue.skill.freeze
```

运行时计划流程：

```text
玩家 JSON 提供技能等级
→ 等级配置解析运行时 Effect 数值
→ BattleFlow 完成真实逻辑结算
→ BattleActionRecord 保存结算结果及 Effect 身份
→ Timeline 播放到 Effect Marker
→ Marker 按 effectKey 找到已经结算的结果
→ 显示伤害数字、血条变化、受击和 Buff 反馈
```

Timeline 不读取 Excel，也不重新计算数值。

### 8.3 多段攻击

如果三段攻击需要分别结算，应在逻辑层创建三个 Effect：

```text
yue.skill.hit_01
yue.skill.hit_02
yue.skill.hit_03
```

如果逻辑上只有一次总伤害，但动画表现为三次击打，可以采用：

```text
前两次命中 → CueOnly
最后一次命中 → 展示总伤害 Effect
```

`attackGroup` 用来表示规则上是否属于同一次攻击；Effect Key 表示具体效果身份；Timeline 时间表示何时展示。三者不能互相替代。

## 9. 角色、技能、Effect、Excel 和 Timeline 的完整关系

以一个具体战技为例：

```text
角色与养成 Excel【计划中拆分】
└─ 角色拥有技能 3005，登记名称和类型

SkillConfig 3005
├─ 目标规则和资源消耗
├─ Effect：主目标伤害
├─ Effect：相邻目标伤害
└─ Effect：施加 Buff

技能与天赋 Excel【计划中】
├─ 主目标伤害 Lv1...LvN
├─ 相邻伤害 Lv1...LvN
└─ Buff 参数 Lv1...LvN

玩家 JSON
└─ 当前技能等级

BattleSequenceDefinition
└─ 技能使用的 Timeline、模板、空间和安全配置

Timeline 副本
├─ Animation Track
├─ StagePose / 整体位移
├─ Camera Shot
├─ Effect Marker
├─ 目标受击提示
├─ 显隐
└─ Audio

BattleActionRecord
└─ 本次行动对实际目标产生的真实结果
```

简化职责如下：

| 系统 | 回答的问题 |
| --- | --- |
| 角色 Excel | 角色拥有什么技能 |
| Unity Effect | 技能由哪些规则效果组成 |
| 技能 Excel | Effect 在每个等级是多少 |
| 玩家 JSON | 当前使用哪个等级 |
| Timeline | 技能如何演、何时显示结果 |
| `BattleFlow` | 本次技能实际结算出了什么 |

## 10. 当前可执行的操作

本节只写当前项目已经存在的操作。

### 10.1 配置 Effect

1. 在 Project 中选择需要编辑的 `SkillConfig.asset`。
2. 确认 `kind`、`element`、战技点、能量、`targetRule` 和 `targetSide`。
3. 在 `effectConfigs` 中新增或编辑 `EffectConfig`。
4. 为成长 Effect 填写非空、稳定的 `key`。
5. 根据 Effect 类型填写 `effectType`、`value`、`scaleStat`、目标设置或 Buff 引用。
6. 需要当前线性技能成长时启用 `growsWithSkill`，并在当前成长配置中提供同名 `effectKey` 条目。
7. 保存资产。

当前 Inspector 仍显示底层字段，尚无类型化 Effect 卡片。

### 10.2 配置 Sequence

1. 创建或选择 `BattleSequenceDefinition`。
2. 设置 `timeline`。
3. 根据技能选择 `Template`。
4. 设置 `casterTrack` 和 `targetTrack`；当前默认值分别为 `Caster` 和 `Target`。
5. 根据模板配置动画、移动、投射物、命中特效或舞台参数。
6. 在角色 Prefab 的 `BattleActorPresentation > Skills` 添加真实 Skill Id 和 Sequence；或者在 BattleScene 的 `BattlePresentationCoordinator` 中配置全局映射。
7. 使用 Skill Studio 进行现有表现预览。

### 10.3 配置当前 Marker

1. 打开对应 Timeline。
2. 添加 `BattleImpactMarker`。
3. 选择 `Kind`。
4. 使用 `ImpactGroup` / `LaunchGroup` 时填写当前 `Effect Group` 序号。
5. 群攻优先使用组事件，不要给每个敌人固定建立一条目标动画轨。
6. 只有一次总伤害时，不要使用多个 Impact Marker 期待重复扣血；额外视觉击打使用 `CueOnly`。
7. 为遗漏结果保留合适的 `FlushRemaining` 策略。

当前 Marker 仍使用索引或序号。调整 `effectConfigs` 顺序后，必须重新检查 Timeline 的 Marker。

## 11. 验证

### 11.1 【当前已实现】验证入口

| 菜单 | 当前覆盖内容 |
| --- | --- |
| `Tools > Battle > Presentation > Verify Skill Templates` | 模板、接近组合、暂停与恢复 |
| `Tools > Battle > Presentation > Verify Presentation` | 现有表现链路回归 |
| `Tools > Battle > Presentation > Verify Camera Tuning` | 相机调参与选择显隐 |
| `Tools > Battle > Presentation > Verify Real Battle Scene` | 真实战斗场景生命周期 |
| `Tools > Battle > Verify Action Submission` | 战斗规则和结构化结算记录 |

现有报告位于：

- `Temp/BattlePresentation/`
- `Temp/BattleActionVerification/`

本轮文档编写没有实际运行上述验证。

### 11.2 【计划中】验收场景

后续实现角色技能工作台、Effect Key Marker 和真实预览后，至少需要验证：

1. 选择真实角色后能列出其真实技能。
2. 真实 SkillConfig 的多个 Effect 可以完整结算并进入表现记录。
3. 调整 Effect List 顺序后，Key 化 Marker 仍展示正确结果。
4. 空 Key、重复 Key 和失效成长引用会被阻止或明确报告。
5. 预览不修改玩家 JSON、真实战斗 Session 或项目 SO。
6. 接近技能在不同目标槽位均能正确到位并归位。
7. 远程技能的发射与命中时机正确。
8. 对我方技能保留相关我方角色。
9. Timeline 正常结束、暂停、停止和异常退出后均恢复位置、显隐和相机。
10. 未编排 Effect 有明确警告，并按约定展示剩余结果。

新验证菜单、报告文件名和报告输出路径均为【待确认】。

## 12. 限制与已知问题

| 限制 | 当前表现或退化方式 |
| --- | --- |
| Skill Studio 不使用真实 SkillConfig | 只能验证表现模板和假数据，不能证明真实多 Effect 技能完整正确 |
| Marker 依赖 Effect 下标或组序号 | 插入、删除或调整 Effect 顺序后需要人工检查 Marker |
| Effect Inspector 是裸 List | 会显示与当前 Effect 类型无关的字段，作者需要理解底层结构 |
| 当前技能成长是线性公式 | 不能表示任意逐级曲线 |
| 当前逐级成长只明确处理 `value` 和 `buffValueMultiplier` | 概率、持续时间、削韧等参数没有逐级解析能力 |
| 通用模板创建向导尚未实现 | 当前需要手工复制样例或创建 Sequence / Timeline |
| 技能等级 Excel 尚未实现 | 不能按本文示例直接填写和导入逐级 Effect 数值 |
| 角色战斗工作台尚未实现 | 角色、技能、Prefab、Sequence、Timeline 和成长仍需分别查找 |
| 持续 Buff / 护盾视觉不属于一次性 Impact | 当前一次性命中特效结束后会清理；长期状态视觉需独立系统 |
| Root Motion 与表现根位移不能同时控制整体位置 | 第一版应使用原地身体动画加表现根节点移动 |
| 没有 `MeleeStand` | 当前近战表现会提示并退化为原地播放，不移动到世界原点 |

## 13. 回滚与关闭方式

### 13.1 本轮文档交付

本轮只新增本文档，没有修改运行时代码、配置资产、Prefab、Timeline、工作簿或玩家存档。

回滚本轮交付时，仅删除：

```text
Docs/CharacterSkillTimelineAndEffectDesign.md
```

不需要恢复 `.meta`、GUID、SO 或玩家 JSON。

### 13.2 后续计划功能

角色工作台、Key 化 Marker、技能等级 Excel 和真实技能预览尚未实现，因此目前没有可执行的功能开关或旧行为恢复入口。后续实施时必须补充：

- 旧 Marker 数据的兼容与迁移方式【待确认】。
- 真实预览功能的关闭方式【待确认】。
- 技能等级配置迁移失败时的恢复方式【待确认】。
- 新工作台是否保留直接使用旧 Inspector 的入口【待确认】。

## 14. 实施顺序

本设计建议按以下顺序落地：

1. 建立只读角色技能工作台骨架，集中展示现有角色、技能、Sequence 和缺失项。
2. 使用真实 `UnitConfig` 和 `SkillConfig` 替换 Skill Studio 的虚构技能预览数据。
3. 为 Effect 增加类型化卡片编辑和稳定 Key 校验。
4. 将 `BattleImpactMarker` 从 Effect 序号迁移到稳定 Key，同时兼容旧数据。
5. 用现有 `MeleeApproach` 能力打通一个真实普攻的接近、攻击、命中、返回和恢复。
6. 用真实战技验证扩散、多 Effect、多目标受击和显隐。
7. 根据实际制作问题决定是否增加新的 Motion、Target Cue、Visibility 或 VFX 轨道。
8. 最后接入独立技能 Excel 和逐级精确数值。

第一条完整纵向链路应验证：

```text
角色
→ 真实技能
→ Effect Key
→ 真实逻辑结算
→ Timeline
→ 动态施法者与目标
→ 命中展示
→ 归位与清理
→ Action 结束
```

---

对应日期：2026-12-02。

验证状态：**未运行**。本轮仅编写设计文档，没有修改或执行战斗、表现、Excel 导入及角色养成验证。
