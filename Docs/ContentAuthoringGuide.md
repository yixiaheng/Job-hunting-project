# Excel 登记与 Unity 规则配置工作流

更新：2026-11-30。工作簿格式 v3。

## 1. 先用哪份表

- **只编辑 `ConfigTables/战斗配置_内容登记.xlsx`。** 这是从你正在编辑的旧中文表升级的正式工作簿，保留尚未导入的新角色与成长行。
- 历史表、资产快照、空模板和示例文件已清理。工作台点击“默认中文表”即可选择此文件。
- 如以后需要导出快照或生成模板，可通过工作台另存；不要覆盖本表中尚未导入的修改。不要直接修改 Meta 版本。

你的 Seraino 旧表已经登记 `growth.Seraino`，但未填完整 CharacterGrowthStages 七行、CharacterRanks 五行，并引用了未登记的 `shard_Seraino`。升级保留这些待办，不猜数值、不自动产生错误拼写的材料。先在 Materials 登记碎片，再补齐子表；各表使用完全一致的 growthId。

此外，当前 Units 中 Seraino 的 growthId 仍为空，需要填为 `growth.Seraino` 才会使用这份成长。

## 2. 职责边界

| 内容 | Excel | Unity |
| --- | --- | --- |
| 角色 | ID、名字、类别、元素、命途、1级属性、固定速度、基础能量、成长ID | 模型prefab、头像、挂点 |
| 成长 | 全局等级曲线、角色经验、材料和消耗、技能上限、升阶、效果成长 | 核对导入结果 |
| 材料 | ID、名字、描述、品质、已有用途、效果数值和比例 | 图标；装备不是材料表管理对象 |
| 技能 | ID、名字、Basic/Skill/Ultimate、设计描述 | 元素、目标、战技点/能量消耗产出、效果和表现 |
| 天赋 | 自定义字符串ID、名字、设计描述 | 触发、条件、计数、目标、有序操作、表现 |
| 关联 | UnitSkills、UnitTalents及解锁等级 | 查看；下次导入以Excel为准 |

描述是给人看的设计意图，不会自动解释成伤害或天赋行为。Excel 不管理 prefab、图片或演出资源ID。

## 3. 一次登记一个新角色

1. 在 Units 填 `unitId=hero.example` 和基础数据。growthId 填 `growth.hero.example`。
2. 在 CharacterGrowth 登记该成长ID，填写经验与已有材料ID。
3. 在 CharacterGrowthStages 添加相同growthId的七行（stage 0—6）；最终阶段突破消耗填0。
4. 在 CharacterRanks 添加五行（rank 1—5）。这里是碎片升阶，与等级突破阶段不同。
5. 新材料先在 Materials 登记；也可以引用当前 ItemCatalog 中已存在的合法材料。
6. 在 Skills 添加三个唯一整数ID、名称、类型和描述，不需要填具体效果。
7. UnitSkills 中 role=Normal、order=0/1/2，关联三个技能；需要天赋专用追击技能时另行登记，可通过天赋操作引用，不必塞进主动按钮列表。
8. Talents 登记如 `talent.hero.example`；UnitTalents 关联角色和该天赋，order从0连续，unlockLevel填1—80。
9. 保存，Unity 菜单 `Tools > Battle > 配置表工作台`，选择新表，校验预览，再应用。
10. ID不存在会创建资产，所有资产创建完成后统一建立关联。同批新材料、成长、技能和天赋互相引用是允许的。

主体表未登记、项目也不存在的引用会报错，不会把拼写错误自动创建为空资产。

## 4. 在 Unity 完善技能

工作台打开“ID / 名称 / 路径查询”可以定位角色、技能、天赋、材料和成长。也可按预览消息定位。

新 SkillConfig 会勾选 `Authoring Draft`，效果列表为空。配置：

1. Element、Target Side、Target Rule。
2. Skill Point Cost/Gain、Energy Cost/Gain。
3. Effect Configs：具体伤害、治疗、护盾、Buff等。已有的效果格式和结算方式继续使用。
4. 点击“补齐效果稳定key”，不会改已有key。复制key到 SkillEffectGrowth 配技能成长。
5. `attackGroup` 默认为0：整个多段技能视为一次攻击。需要分成多个真实攻击时，按连续组0、1等配置；同组的效果放在一起。
6. 检查效果后取消 `Authoring Draft`。草稿技能不能正式执行或作为完整角色入场。
7. 在角色prefab的 BattleActorPresentation 中绑定技能ID与Sequence，继续使用原Skill Studio、Timeline、挂点和命中标记流程。

`deferSelfAdvance` 为兼容现有自身行动提前而保留：普通技能保持默认勾选；需要直接修改已经重排的行动轴（例如行动结束天赋）才取消。

表格重导入只更新技能ID、名字、类型、设计描述，不覆盖上述效果、目标、消耗、草稿状态和表现引用。

## 5. 在 Unity 完善天赋

选中新天赋资产，Excel登记信息在顶部。具体能力配置在 States 和 Rules；完成后勾选 `Authoring Complete`。未完成或空规则天赋不生效，并在完整性检查中提示。

### States：本场状态

| 字段 | 含义 |
| --- | --- |
| Key | 本天赋内唯一计数名，如 `charge` |
| Initial | 入场初值 |
| Capacity | 上限 |
| Reset | None不自动重置；Attack/Action/OwnerTurn/Wave按对应周期恢复初值 |

每名单位独立持有计数，绝不写回SO或玩家JSON。

### Rules：触发规则

| 字段 | 含义 |
| --- | --- |
| Key | 唯一规则名 |
| Trigger | BattleStart/WaveStart、TurnStart/TurnEnd、ActionEnd/AttackEnd、Damage/Heal、Buff增删刷新过期、Kill、StateChanged |
| Relation | Self自己、Ally其他队友、Enemy敌方、Any任意；Damage按受击者判断，其它事件按事件来源判断 |
| Priority | 大值先执行，同值按单位及规则的稳定顺序 |
| Chance | 0—1固定概率，不是效果命中/抵抗概率 |
| Limit Period / Max Triggers | 在指定周期内最多触发几次；None不限 |
| Deduplicate | 同一攻击/行动等周期只触发一次；与最大次数限制区分 |
| Any | 多个条件组任一成立；组内All全部成立；没有组视为无条件 |
| Operations | 条件满足后的有序操作，每条规则最多一个追击或反击请求 |

正常回合重置只发生在普通行动轴回合，插队大招、反击和追击不重置该额度。

### 数值 Number

Source可选常量、拥有者/目标/事件来源属性、生命比例、已损失生命、事件实际量、计数、伤害目标数、治疗目标数。计算为：

`基础来源 × Multiplier + Offset`，可用 Clamp 和 Limits限制。

Constant的基础来源固定1，所以固定加1配置 Multiplier=1、Offset=0；固定加5配置 Multiplier=5。倍率条件检查生命比例20%时比较值填0.2。

### Operations

- Effect：统一伤害、治疗、护盾、能量、战技点、Buff与行动提前服务；Dynamic Value开启后用Number替换Effect.value。
- AddState/SetState/ConsumeState：修改本天赋计数；消耗不足不执行该规则。
- FollowUp/Counter：引用已完成SkillConfig；根据目标查询和fallback排队。当前行动表现结束后才开始下一次演出。
- Target：Owner、EventSource、EventTarget、MainTarget、Affected、Healed、Allies、OtherAllies、Enemies、AdjacentEnemies；可排序并限制目标数。

### 示例：自己每攻击两次追加攻击

1. States添加 `charge`，Initial=0、Capacity=2、Reset=None。
2. 第一条规则：Key=`gain`、Trigger=AttackEnd、Relation=Self、Chance=1；操作AddState，State=charge，Number常量1。
3. 第二条规则：Key=`follow`、Trigger=StateChanged、Relation=Self、Chance=1。
4. Any中建一个组，All中一个Number条件：Source=State、State=charge、Multiplier=1、Comparison=GreaterOrEqual、Value=2。
5. Operations第0项ConsumeState，State=charge，Number常量2。
6. 第1项FollowUp，Skill拖入已配置追击技能，Target=Enemies；Fallback按需要选择Cancel或AutoSelectFirst。
7. 勾选Authoring Complete。角色UnitTalents解锁等级先填1测试。

追击预约期间锁定消耗和规则，取消/执行失败退还预约计数及次数。反应链禁止同一规则递归重入，另有16层来源链和256命令保护。日志通过 `BattleFlow.Reactions.Trace` 查看。

本版不包含召唤、复活、致命伤拦截、伤害分摊和完整伤害乘区。这些需要以后新增底层模块，不能只写中文描述。

## 6. 重导入与保护

- 角色、技能、天赋和材料按ID原位更新，已有.meta/GUID保留。
- Units出现的角色，其UnitSkills、UnitTalents是完整定义。删光关联表示解除，工作台要求清空确认。
- Unity编辑的技能/天赋规则、模型、图片及演出不由表格覆盖。
- 未列出的主体不删除；改ID表示新增。
- 成长子表仍完整替换；已有技能效果key不得随意改名，否则成长引用报错。
- “保存后自动校验”只更新预览，不自动应用。
- 导入成功不等于角色制作完成。`Tools > Battle > 检查选中角色配置`检查模型、头像、成长、技能、天赋和专属演出；公共场景演出映射需实战核对。
- Excel仅创建和登记内容，不自动发角色、不改存档、不改变编队。

现有六个角色天赋已转换为独立资产，位于 `Assets/Config/Battle&Character/Talents/`。角色原文件备份在 `ConfigImportBackups/TalentMigration-*/`。旧天赋字段暂保留为兼容来源；角色使用新天赋关联后不再执行旧分支。

## 7. 验证入口

`Tools > Battle > Verify Content Authoring`：临时资产的同批新增、重导入保留、无变化导入、失败恢复、引用检查、规则执行和六个旧天赋。

验证报告位于 `Temp/ContentAuthoring/`；最终归档位于 `Docs/Verification/ContentAuthoring/`。这些是编辑器与逻辑验证，不代替你自制模型、动画和特效的Play Mode视觉验收。
