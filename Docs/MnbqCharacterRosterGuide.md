# 新角色基础配置交付说明

完成日期：2026-12-01。

本次新增8名角色，保留塞拉伊诺已有配置，完全排除弓道娘·弓箭手。没有向真实玩家存档发放角色，也没有修改当前编队。

## 角色配置

ID严格采用用户提供的首选英文版本，包含其中的空格。请使用完整ID调用角色服务，勿根据资产文件名反推ID；资产文件名由导入器作路径安全处理并附加哈希。

| 显示名称 | 角色ID | 元素／命途 | 1级生命／攻击／防御／速度 | 普攻／战技／终结技ID |
| --- | --- | --- | --- | --- |
| 拉斐尔·戴克斯 | Raphael Dax_Green Dual Blades | 风／巡猎 | 135／78／20／115 | 3001／3002／3003 |
| 月雪命 | Yuexueming_Ice Two-Handed Sword | 冰／巡猎 | 145／82／22／106 | 3004／3005／3006 |
| 海因里希·昆哈特 | Heinrich Kunhardt_Blood Red Dual Blades | 火／毁灭 | 165／75／24／102 | 3007／3008／3009 |
| 爱丽丝 | Alice_Scythe | 虚数／毁灭 | 155／80／22／108 | 3010／3011／3012 |
| 艾米莉欧·史维特莱德 | Emilio Sweetride_Greatsword | 量子／毁灭 | 180／76／28／96 | 3013／3014／3015 |
| 薇拉·瓦尔基里 | Vera Valkyrie_Warhammer | 物理／存护 | 200／42／45／98 | 3016／3017／3018 |
| 高崎明良 | Takahashi Akira_Electric Guitar | 雷／虚无 | 155／65／26／110 | 3019／3020／3021 |
| 鸟娘 | Bird Girl_Flight Wings | 火／同谐 | 175／48／30／116 | 3022／3023／3024 |

按用户最新名单，以武器匹配资源：月雪命绑定当前名为“海因里希·昆哈特_冰双手剑”的prefab与图片；海因里希绑定当前名为“月言命_血红双刃”的prefab与图片。资源原文件未改名，其GUID保持。头像全部引用图片下面的Sprite子资源。

塞拉伊诺继续使用已有ID `Seraino`，未改成 `Seraino_Mage`。保留已有模型、头像、成长、技能及所有数值。同步了Excel中的现有角色字段、成长引用与201/202/203三个技能关联，避免整表重导入时解绑。UnitCatalog内同一Seraino对象原有的重复登记已去重。

## 成长规则

- 每名新角色独立一份CharacterGrowthConfig，ID为 `growth.<完整角色ID>`。
- 基础属性为UnitConfig独占BaseStats子资源；自然等级成长继续使用现有共享七阶段曲线，80级满突破系数7.35。
- 基础暴击率5%、爆伤50%；速度、双爆、元素及击破属性不自然随等级增长。初始元素加伤、击破特攻与效率加成为0。
- 初始能量0，上限100。技能后续制作时可以调整。
- 升级经验、突破材料消耗、技能等级上限、升阶碎片消耗沿用Seraino的标准。
- 每人独立专属碎片材料，ID为 `shard_<完整角色ID>`；复用character_exp、character_ascension、skill_manual。
- 成长主属性：重锤防御、鸟娘生命，其余攻击。天赋和专属机制未配置。

## 到哪里继续配置

| 内容 | 位置 |
| --- | --- |
| 唯一正式工作簿 | ConfigTables/战斗配置_内容登记.xlsx |
| 角色SO | Assets/Config/Battle/Units/Allies/ |
| 每人独立成长SO | Assets/Config/Character/Growth/ |
| 技能SO | Assets/Config/Battle/Skills/，3001—3024 |
| 新碎片材料 | Assets/Config/Inventory/Materials/ |
| 模型 | Assets/Prefabs/Ally/ |
| 头像 | Assets/Art/Character/Pictures/，绑定子Sprite |

每名角色的三个技能已建立并关联，均为Authoring Draft、空效果列表。只设置身份、名称、技能类型、设计描述及元素。目标、消耗、伤害、Buff、移动、Timeline、特效和音效由后续制作补齐。完成规则后再取消Authoring Draft并配置角色prefab上的技能演出映射。当前不能把草稿角色视为完整可战斗角色。

Excel继续负责数值与登记；Unity负责技能具体行为、模型、图片与演出。保持唯一正式工作簿，不使用Temp中的临时验证表进行日常配置。

## 验证与已知问题

本次Unity编辑器实际执行：

- 140项新角色检查通过：身份、元素／命途、武器对应模型、子Sprite、独立成长与材料、三个有序独立草稿技能、角色目录登记、80级计算、战斗属性快照、内存档案获得角色与服务可见性、整表校验。
- 重复导入本批角色：0个资产变化，模型与图片绑定保留。
- 共享成长104项检查通过。
- Battle服务、资源、敌人决策、结算、多波战斗和持久化六组检查通过。
- 旧六角色养成夹具未全通过：旧Ally_A当前命途为Harmony，而夹具在CharacterProgressionVerification.CombatChecks中要求旧六人中存在Preservation，First查询抛错。未为通过测试而改动旧角色。新角色自身获得／服务读取已用独立内存档案验证。
- 正式工作簿仍预览到旧Aegis的既有命途差异（Unity为Harmony，Excel为Preservation）。本次未应用这个范围外变更；后续整表导入前请核对该差异。
- 未进行新角色技能的Play Mode演出验收，因为技能按要求保持空草稿。

详细报告：Docs/Verification/MnbqRoster/Results.json。

应用前对已有配置与meta做了哈希和备份；完成后旧配置中仅两个目录资产发生变化（UnitCatalog登记／去重、ItemCatalog新增碎片登记），其他已有配置及弓箭手prefab/meta保持一致。备份位于ConfigImportBackups/MnbqRoster-20261201-115237/。

本次导入触发了现有导入器在Windows/Unity中替换manifest时的IO异常，已自动回滚。修正为带previous备份的清单原子替换后重试成功，完整保留恢复入口；未通过绕开校验或直接改写业务YAML创建资源。

## 编辑器入口

- Tools > MNBQ Characters > Verify Planned Roster：重新检查这批初始草稿配置。用户开始制作技能后，空草稿断言会按预期不再成立。
- Register Planned Roster是本次显式一次性登记入口，已存在角色时会拒绝重建，避免覆盖后续手工配置；不会因为Unity重编译自动改写资产。
