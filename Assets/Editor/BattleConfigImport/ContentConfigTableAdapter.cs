using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Battle.Logic;
using Game.Inventory;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Battle.Editor.ConfigImport
{
    /// <summary>Version 3: Excel owns registration, Unity owns executable skill/talent behavior.</summary>
    public sealed class ContentConfigTableAdapter : IConfigTableAdapter
    {
        private readonly string destination;
        public ContentConfigTableAdapter() : this("Assets/Config") { }
        internal ContentConfigTableAdapter(string destination) { this.destination = destination; }
        private static TableColumn S(string n, string d, bool empty = false) => new(n, d, typeof(string), allowEmpty: empty);
        private static TableColumn I(string n, string d, int min = 0) => new(n, d, typeof(int), minimum: min);
        internal static readonly IReadOnlyList<TableSchema> ContentSchemas = new[]
        {
            BattleTableSchema.Get("Units"),
            new TableSchema("Skills", I("skillId", "稳定技能ID；正整数", 1), S("name", "技能名称"),
                new TableColumn("kind", "Basic普攻 / Skill战技 / Ultimate终结技", typeof(SkillKind)), S("description", "设计意图；不会自动生成具体效果", true)),
            BattleTableSchema.Get("UnitSkills"),
            new TableSchema("Materials", S("itemId", "稳定材料ID；新ID自动创建并登记"), S("name", "材料名称"), S("description", "材料说明", true),
                new TableColumn("rarity", "品质；代码见Enums", typeof(ItemRarity)), new TableColumn("useKind", "现有道具用途；代码见Enums", typeof(ItemUseKind)),
                new TableColumn("effectValue", "效果数值；非负", typeof(float), minimum: 0), new TableColumn("effectRatio", "效果比例；0.2=20%", typeof(float), minimum: 0),
                new TableColumn("requiresTarget", "使用是否指定角色", typeof(bool))),
            new TableSchema("Talents", S("talentId", "自定义稳定ID；无需修改C#角色枚举"), S("name", "天赋名称"), S("description", "设计说明；具体规则在Unity配置", true)),
            new TableSchema("UnitTalents", S("unitId", "所属角色必须出现在Units"), S("talentId", "本次登记或已有的天赋ID"), I("order", "从0连续"), I("unlockLevel", "解锁等级1—80", 1))
        }.Concat(GrowthConfigTables.Schemas.Select(s => s.Name == "CharacterGrowth"
            ? new TableSchema(s.Name, s.Columns.Where(c => !new[] { "talent", "talentValue", "talentSecondary", "talentEnergy", "talentDuration", "talentUnlockLevel" }.Contains(c.Name)).ToArray()) : s)).ToArray();
        public IReadOnlyList<TableSchema> Schemas => ContentSchemas;
        public ConfigTableData Parse(string path, List<ImportMessage> messages)
        {
            return ConfigWorkbook.Read(path, Schemas, messages);
        }
        private static ConfigRow Row(string sheet, params object[] pairs)
        { var r = new ConfigRow { Sheet = sheet }; for (int i = 0; i < pairs.Length; i += 2) r.Values[(string)pairs[i]] = pairs[i + 1]; return r; }

        public ConfigTableData Export(ConfigAssetIndex index, List<ImportMessage> messages)
        {
            // Do not use legacy Export: draft skills are intentionally valid registrations.
            var data = new ConfigTableData();
            foreach (var schema in Schemas) data.MutableRows(schema.Name);
            foreach (var p in index.Units.OrderBy(p => p.Key))
            {
                var u = p.Value; var r = BattleTableSchema.FromObject("Units", u);
                r.Values["unitType"] = index.Kinds[p.Key]; r.Values["growthId"] = GrowthConfigTables.Id(u.growth); data.Add(r);
                for (int n = 0; n < u.skills.Count; n++)
                    if (u.skills[n] != null) data.Add(Row("UnitSkills", "unitId", u.id, "skillId", u.skills[n].id, "role", UnitSkillRole.Normal, "order", n));
                if (u.talentAction != null) data.Add(Row("UnitSkills", "unitId", u.id, "skillId", u.talentAction.id, "role", UnitSkillRole.TalentAction, "order", 0));
                for (int n = 0; n < u.Talents.Count; n++)
                    if (u.Talents[n]?.Talent != null) data.Add(Row("UnitTalents", "unitId", u.id, "talentId", u.Talents[n].Talent.Id, "order", n, "unlockLevel", u.Talents[n].UnlockLevel));
            }
            foreach (var s in index.Skills.Values.OrderBy(s => s.id)) data.Add(Row("Skills", "skillId", s.id, "name", s.Name, "kind", s.kind, "description", s.DesignDescription ?? ""));
            foreach (var t in index.Talents.Values.OrderBy(t => t.Id)) data.Add(Row("Talents", "talentId", t.Id, "name", t.DisplayName, "description", t.DesignDescription ?? ""));
            foreach (var m in index.Materials.Values.Where(m => m.category == ItemCategory.Material && !m.IsEquipment).OrderBy(m => m.id))
                data.Add(Row("Materials", "itemId", m.id, "name", m.displayName, "description", m.description ?? "", "rarity", m.rarity, "useKind", m.useKind, "effectValue", m.effectValue, "effectRatio", m.effectRatio, "requiresTarget", m.requiresTarget));
            GrowthConfigTables.Export(data, index);
            foreach (var r in data.Rows("CharacterGrowth"))
                foreach (var key in r.Values.Keys.Where(k => k.StartsWith("talent", StringComparison.Ordinal)).ToArray()) r.Values.Remove(key);
            data.Metadata["formatVersion"] = "3";
            return data;
        }

        private ConfigTableData Expanded(ConfigTableData source, ConfigAssetIndex index)
        {
            var d = new ConfigTableData(); foreach (var p in source.Metadata) d.Metadata[p.Key] = p.Value;
            foreach (var table in source.Tables) foreach (var row in table.Value) d.Add(ConfigRow.Create(row.Sheet, row.Values));
            foreach (var schema in BattleTableSchema.All) d.MutableRows(schema.Name);
            var originals = d.MutableRows("Skills").ToArray(); d.MutableRows("Skills").Clear();
            foreach (var r in originals)
            {
                index.Skills.TryGetValue(r.Id == "" ? 0 : r.Get<int>("skillId"), out var existing);
                var temp = existing != null ? existing : ScriptableObject.CreateInstance<SkillConfig>();
                var full = BattleTableSchema.FromObject("Skills", temp); full.Values["skillId"] = r.Get<int>("skillId"); full.Values["name"] = r.Get<string>("name"); full.Values["kind"] = r.Get<SkillKind>("kind"); d.Add(full);
                int n = 0;
                foreach (var e in temp.effectConfigs ?? new())
                {
                    if (e == null) continue;
                    var effect = BattleTableSchema.FromObject("SkillEffects", e); effect.Values["skillId"] = full.Get<int>("skillId"); effect.Values["order"] = n++; d.Add(effect);
                }
                if (existing == null) Object.DestroyImmediate(temp);
            }
            foreach (var r in d.Rows("CharacterGrowth"))
            {
                index.Growths.TryGetValue(r.Id, out var old);
                var defaults = old != null ? old : ScriptableObject.CreateInstance<Game.Characters.CharacterGrowthConfig>();
                foreach (var c in GrowthConfigTables.Schemas.Single(s => s.Name == "CharacterGrowth").Columns.Where(c => c.Name.StartsWith("talent", StringComparison.Ordinal)))
                    r.Values[c.Name] = BattleTableSchema.ReadField(defaults, c.AssetField);
                if (old == null) Object.DestroyImmediate(defaults);
            }
            BattleTableSchema.CompleteLegacyUnitColumns(d, index);
            return d;
        }

        public void Validate(ConfigTableData data, ConfigAssetIndex index, List<ImportMessage> messages)
        {
            if (data.Metadata.TryGetValue("formatVersion", out var v) && v != "3")
            { messages.Add(new(ImportMessageKind.Warning, "Meta", 3, "B", "", "旧版仅供预览；请另存为新版，具体行为以Unity资产为准。")); return; }
            void Error(ConfigRow r, string c, string detail) => messages.Add(r.Message(ImportMessageKind.Error, c, detail));
            foreach (string table in new[] { "Units", "Skills", "Materials", "Talents" })
                foreach (var g in data.Rows(table).GroupBy(r => r.Id).Where(g => g.Count() > 1)) foreach (var r in g) Error(r, "", "重复ID：" + r.Id);
            foreach (string table in new[] { "UnitSkills", "UnitTalents" })
            {
                foreach (var r in data.Rows(table))
                {
                    if (!data.Rows("Units").Any(u => u.Id == r.Id)) Error(r, "unitId", "关联的主体必须出现在Units。");
                    bool exists = table == "UnitSkills" ? index.Skills.ContainsKey(r.Get<int>("skillId")) || data.Rows("Skills").Any(s => s.Get<int>("skillId") == r.Get<int>("skillId"))
                        : index.Talents.ContainsKey(r.Get<string>("talentId")) || data.Rows("Talents").Any(t => t.Id == r.Get<string>("talentId"));
                    if (!exists) Error(r, "", "引用未登记，不能按拼写自动创建。");
                    if (table == "UnitTalents" && r.Get<int>("unlockLevel") > 80) Error(r, "unlockLevel", "解锁等级不能超过80。");
                }
                foreach (var group in data.Rows(table).GroupBy(r => r.Id + (table == "UnitSkills" ? ":" + r.Get<UnitSkillRole>("role") : "")))
                {
                    var rows = group.OrderBy(r => r.Get<int>("order")).ToArray();
                    for (int n = 0; n < rows.Length; n++) if (rows[n].Get<int>("order") != n) Error(rows[n], "order", "顺序必须从0连续且唯一。");
                    if (table == "UnitSkills" && rows[0].Get<UnitSkillRole>("role") == UnitSkillRole.TalentAction && rows.Length > 1) Error(rows[0], "role", "天赋行动最多一条。");
                    if (table == "UnitTalents" && rows.Select(r => r.Get<string>("talentId")).Distinct().Count() != rows.Length) Error(rows[0], "talentId", "同一角色不能重复关联同一天赋。");
                }
            }
            foreach (var r in data.Rows("Materials"))
                if (index.Materials.TryGetValue(r.Id, out var item) && (item.IsEquipment || item.category != ItemCategory.Material)) Error(r, "itemId", "已有ID属于非材料物品，不允许转换。");
            if (data.Rows("Materials").Count > 0 && index.Items == null) messages.Add(new(ImportMessageKind.Error, "Materials", 0, "", "", "找不到唯一ItemCatalog。"));
            if (data.Rows("Units").Any(r => r.Get<UnitTableKind>("unitType") == UnitTableKind.Ally) && index.Catalog == null) messages.Add(new(ImportMessageKind.Error, "Units", 0, "", "", "找不到唯一UnitCatalog。"));
            foreach (var r in data.Rows("Units"))
            {
                if (r.Get<int>("startEnergy") > r.Get<int>("maxEnergy")) Error(r, "startEnergy", "初始能量不能超过上限。");
                if (index.Kinds.TryGetValue(r.Id, out var kind) && kind != r.Get<UnitTableKind>("unitType")) Error(r, "unitType", "首版不允许转换已有单位类别。");
            }
            GrowthConfigTables.Validate(Expanded(data, index), index, messages);
            foreach (var r in data.Rows("Skills"))
                if (!index.Skills.TryGetValue(r.Get<int>("skillId"), out var s) || s.IsAuthoringDraft || s.effectConfigs == null || s.effectConfigs.Count == 0)
                    messages.Add(r.Message(ImportMessageKind.Warning, "", "[待完善] 技能将登记为草稿，请在Unity配置目标、消耗和具体效果。"));
            foreach (var r in data.Rows("Talents"))
                if (!index.Talents.TryGetValue(r.Id, out var t) || t.IsDraft) messages.Add(r.Message(ImportMessageKind.Warning, "", "[待完善] 天赋具体规则为空，在Unity配置后生效。"));
        }

        public IReadOnlyList<ConfigAssetUpdate> BuildUpdates(ConfigTableData data, ConfigAssetIndex index, List<ImportMessage> messages)
        {
            if (!data.Metadata.TryGetValue("formatVersion", out var v) || v != "3") return Array.Empty<ConfigAssetUpdate>();
            var result = new List<ConfigAssetUpdate>();
            var expanded = Expanded(data, index);
            result.AddRange(GrowthConfigTables.BuildUpdates(expanded, index, destination + "/Character", messages));
            void Add<T>(string table, ConfigRow row, T old, bool changed, Action<T, Dictionary<string, Object>> apply, string folder) where T : ScriptableObject
            {
                if (!changed) { messages.Add(row.Message(ImportMessageKind.Unchanged, "", "表格字段无变化；Unity配置保持。")); return; }
                folder = folder.Replace("Assets/Config", destination);
                string key = table + "/" + row.Id, path = old != null ? AssetDatabase.GetAssetPath(old) : BattleConfigTableAdapter.NewPath(folder, "", row.Id).Replace("//", "/");
                Action<Dictionary<string, Object>> action = map => apply(old != null ? old : (T)map[key], map);
                string detail = "新增登记 " + key;
                if (old != null)
                {
                    detail = "更新表格字段 " + key;
                    foreach (var column in Schemas.Single(s => s.Name == row.Sheet).Columns)
                    {
                        string field = column.AssetField;
                        if (row.Sheet == "Skills") field = column.Name == "name" ? "Name" : column.Name == "description" ? "designDescription" : column.Name == "skillId" ? "id" : column.Name;
                        if (row.Sheet == "Talents") field = column.Name == "talentId" ? "id" : column.Name == "name" ? "displayName" : "designDescription";
                        if (row.Sheet == "Materials") field = column.Name == "itemId" ? "id" : column.Name == "name" ? "displayName" : column.Name;
                        if (field == null || !row.Values.ContainsKey(column.Name)) continue;
                        object before = BattleTableSchema.ReadField(old, field), after = row.Values[column.Name];
                        if (!Equals(before ?? "", after)) detail += "\n" + column.Name + ": " + BattleTableSchema.Text(before) + " → " + BattleTableSchema.Text(after);
                    }
                    if (row.Sheet == "Units") detail += "\n技能与天赋关联以本次表格完整定义为准，Unity效果与资源保持。";
                }
                var update = old == null ? ConfigAssetUpdate.ForNew<T>(key, path, detail, action) : ConfigAssetUpdate.ForExisting(old, detail, action);
                if (old == null && (File.Exists(path) || File.Exists(path + ".meta"))) messages.Add(row.Message(ImportMessageKind.Error, "", "新路径已占用：" + path));
                result.Add(update); messages.Add(row.Message(old == null ? ImportMessageKind.Added : ImportMessageKind.Modified, "", update.Description + "\n" + path));
            }
            foreach (var r in data.Rows("Skills"))
            {
                index.Skills.TryGetValue(r.Get<int>("skillId"), out var old);
                Add("Skills", r, old, old == null || old.Name != r.Get<string>("name") || old.kind != r.Get<SkillKind>("kind") || (old.DesignDescription ?? "") != r.Get<string>("description"), (s, _) =>
                { bool fresh = old == null; s.id = r.Get<int>("skillId"); s.Name = r.Get<string>("name"); s.kind = r.Get<SkillKind>("kind"); s.SetAuthoringInfo(r.Get<string>("description"), fresh || s.IsAuthoringDraft); if (fresh) s.effectConfigs = new(); }, "Assets/Config/Battle/Skills");
            }
            foreach (var r in data.Rows("Talents"))
            {
                index.Talents.TryGetValue(r.Id, out var old);
                Add("Talents", r, old, old == null || old.DisplayName != r.Get<string>("name") || (old.DesignDescription ?? "") != r.Get<string>("description"),
                    (t, _) => t.InitializeIdentity(r.Id, r.Get<string>("name"), r.Get<string>("description")), "Assets/Config/Battle/Talents");
            }
            foreach (var r in data.Rows("Materials"))
            {
                index.Materials.TryGetValue(r.Id, out var old);
                bool changed = old == null || old.displayName != r.Get<string>("name") || (old.description ?? "") != r.Get<string>("description") || old.rarity != r.Get<ItemRarity>("rarity") || old.useKind != r.Get<ItemUseKind>("useKind") || old.effectValue != r.Get<float>("effectValue") || old.effectRatio != r.Get<float>("effectRatio") || old.requiresTarget != r.Get<bool>("requiresTarget");
                Add("Materials", r, old, changed, (m, _) => { m.id = r.Id; m.displayName = r.Get<string>("name"); m.description = r.Get<string>("description"); m.category = ItemCategory.Material; m.rarity = r.Get<ItemRarity>("rarity"); m.useKind = r.Get<ItemUseKind>("useKind"); m.effectValue = r.Get<float>("effectValue"); m.effectRatio = r.Get<float>("effectRatio"); m.requiresTarget = r.Get<bool>("requiresTarget"); }, "Assets/Config/Inventory/Materials");
            }
            foreach (var r in data.Rows("Units"))
            {
                index.Units.TryGetValue(r.Id, out var old);
                var full = expanded.Rows("Units").First(u => u.Id == r.Id);
                var links = data.Rows("UnitSkills").Where(x => x.Id == r.Id).OrderBy(x => x.Get<int>("order")).ToArray();
                var talents = data.Rows("UnitTalents").Where(x => x.Id == r.Id).OrderBy(x => x.Get<int>("order")).ToArray();
                string Skills(UnitConfig u) => string.Join(",", (u.skills ?? new()).Select(s => s?.id)) + "/" + (u.talentAction?.id ?? 0);
                string nextSkills = string.Join(",", links.Where(x => x.Get<UnitSkillRole>("role") == UnitSkillRole.Normal).Select(x => x.Get<int>("skillId"))) + "/" + (links.FirstOrDefault(x => x.Get<UnitSkillRole>("role") == UnitSkillRole.TalentAction)?.Get<int>("skillId") ?? 0);
                string oldTalents = old == null ? "" : string.Join(",", old.Talents.Select(t => t.Talent?.Id + ":" + t.UnlockLevel));
                string nextTalents = string.Join(",", talents.Select(t => t.Get<string>("talentId") + ":" + t.Get<int>("unlockLevel")));
                bool changed = old == null || BattleTableSchema.Get("Units").Columns.Where(c => c.AssetField != null).Any(c => !Equals(BattleTableSchema.ReadField(old, c.AssetField), full.Values[c.Name])) || GrowthConfigTables.Id(old.growth) != full.Get<string>("growthId") || Skills(old) != nextSkills || oldTalents != nextTalents;
                
                Add("Units", full, old, changed, (u, map) =>
                {
                    UnitBaseStatsAuthoring.Ensure(u); BattleTableSchema.Assign(full, u);
                    u.growth = full.Get<string>("growthId").Length == 0 ? null : (Game.Characters.CharacterGrowthConfig)map["Growth/" + full.Get<string>("growthId")];
                    u.skills = links.Where(x => x.Get<UnitSkillRole>("role") == UnitSkillRole.Normal).Select(x => (SkillConfig)map["Skills/" + x.Get<int>("skillId")]).ToList();
                    var action = links.FirstOrDefault(x => x.Get<UnitSkillRole>("role") == UnitSkillRole.TalentAction); u.talentAction = action == null ? null : (SkillConfig)map["Skills/" + action.Get<int>("skillId")];
                    if (old == null || oldTalents != nextTalents) u.SetTalentBindings(talents.Select(t => new BattleTalentBinding((BattleTalentConfig)map["Talents/" + t.Get<string>("talentId")], t.Get<int>("unlockLevel"))).ToList());
                    EditorUtility.SetDirty(u.BaseStats);
                }, "Assets/Config/Battle/Units/" + (r.Get<UnitTableKind>("unitType") == UnitTableKind.Ally ? "Allies" : "Enemies"));
                if (result.LastOrDefault()?.Existing == old && old != null && (old.skills.Count > 0 && links.Length == 0 || old.Talents.Count > 0 && talents.Length == 0)) result.Last().RequiresClearConfirmation = true;
            }
            var addUnits = data.Rows("Units").Where(r => r.Get<UnitTableKind>("unitType") == UnitTableKind.Ally && (!index.Units.TryGetValue(r.Id, out var u) || !index.Catalog.Units.Contains(u))).ToArray();
            if (addUnits.Length > 0) result.Add(ConfigAssetUpdate.ForExisting(index.Catalog, "登记新我方角色", map => { foreach (var r in addUnits) index.Catalog.Register((UnitConfig)map["Units/" + r.Id]); }));
            var addMaterials = data.Rows("Materials").Where(r => !index.Materials.TryGetValue(r.Id, out var m) || !index.Items.items.Contains(m)).ToArray();
            if (addMaterials.Length > 0) result.Add(ConfigAssetUpdate.ForExisting(index.Items, "登记新材料", map => { foreach (var r in addMaterials) index.Items.items.Add((ItemConfig)map["Materials/" + r.Id]); }));
            return result;
        }
    }
}
