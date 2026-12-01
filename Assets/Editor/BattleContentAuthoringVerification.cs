using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Battle.Editor.ConfigImport;
using Battle.Logic;
using Game.Characters;
using Game.Inventory;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class BattleContentAuthoringVerification
{
    public static void Regress()
    {
        Directory.CreateDirectory("Temp/ContentAuthoring");
        var results = new Dictionary<string, string>();
        void Run(string name, Action action) { try { action(); results[name] = "passed"; } catch (Exception e) { results[name] = e.ToString(); } }
        Run("SharedGrowth", CharacterSharedGrowthVerification.Run);
        Run("LegacyExcelImport", BattleConfigImportVerification.Run);
        Run("GrowthExcelImport", GrowthConfigImportVerification.Run);
        Run("CharacterProgression", CharacterProgressionVerification.Run);
        Run("CharacterProgression.SixCharacterFixture", ProgressionFixture);
        Run("BattleAction", BattleActionVerification.Run);
        foreach (string method in new[] { "ServiceChecks", "ResourceChecks", "EnemyDecisionChecks", "ResolutionChecks", "WaveChecks", "PersistenceChecks" })
            Run("Battle." + method, () => typeof(BattleActionVerification).GetMethod(method, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, null));
        foreach (string method in new[] { "AuthoringRoundTrip", "FollowingProjectile" })
            Run("Presentation." + method, () => typeof(BattleSkillVerification).GetMethod(method, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, null));
        File.WriteAllText("Temp/ContentAuthoring/regression.json", Newtonsoft.Json.JsonConvert.SerializeObject(results, Newtonsoft.Json.Formatting.Indented));
    }
    private static void ProgressionFixture()
    {
        var source = AssetDatabase.LoadAssetAtPath<PlayerRuntimeConfig>("Assets/Resources/Bootstrap/PlayerRuntimeConfig.asset");
        var runtime = Object.Instantiate(source); var catalog = ScriptableObject.CreateInstance<UnitCatalog>();
        var clones = new List<UnitConfig>();
        try
        {
            foreach (var u in source.units.Units.Where(u => u != null && u.growth != null && u.growth.talent != CharacterTalent.None).Take(6))
            {
                var clone = Object.Instantiate(u); clones.Add(clone);
                var so = new SerializedObject(clone); so.FindProperty("usesTalentAssets").boolValue = false; so.FindProperty("talents").arraySize = 0; so.ApplyModifiedPropertiesWithoutUndo();
                catalog.Register(clone);
            }
            runtime.units = catalog; CharacterProgressionVerification.RuntimeForVerification = runtime;
            CharacterProgressionVerification.Run();
        }
        finally
        { CharacterProgressionVerification.RuntimeForVerification = null; foreach (var c in clones) Object.DestroyImmediate(c); Object.DestroyImmediate(catalog); Object.DestroyImmediate(runtime); }
    }
    public static void Workbooks()
    {
        Directory.CreateDirectory("Temp/ContentAuthoring");
        string root = "Assets/Config";
        var messages = ConfigImportService.Export("ConfigTables/战斗配置_内容登记_当前资产.xlsx", root, false).ToList();
        messages.AddRange(ConfigImportService.Export("ConfigTables/战斗配置_内容登记模板.xlsx", root, true));
        messages.AddRange(ContentWorkbookUpgrade.Upgrade("ConfigTables/战斗配置.xlsx", "ConfigTables/战斗配置_内容登记.xlsx", root));
        var exampleIndex = new ConfigAssetIndex(root, messages);
        var exampleSource = ConfigImportService.Adapter.Export(exampleIndex, messages);
        var templateOwner = exampleIndex.Units.Values.FirstOrDefault(u => u.growth != null);
        if (templateOwner != null)
        {
            var example = ConfigBatchAuthoring.Build(exampleSource, exampleIndex, new ConfigBatchRequest
            { Recipe = ConfigRecipe.CopyUnit, SourceId = templateOwner.id, UnitPrefix = "ExampleHero_", NamePrefix = "示例新角色", StartSkillId = 880001, Kind = UnitTableKind.Ally, CloneSkills = true });
            var added = example.Rows("Units").Single(u => u.Id == "ExampleHero_1");
            example.MutableRows("UnitTalents").RemoveAll(r => r.Id == added.Id);
            example.Add(R("Talents", "talentId", "talent.ExampleHero.Charge", "name", "示例叠层追击", "description", "每攻击两次发动追加攻击，具体规则在Unity配置。"));
            example.Add(R("UnitTalents", "unitId", added.Id, "talentId", "talent.ExampleHero.Charge", "order", 0, "unlockLevel", 1));
            ConfigWorkbook.Write("ConfigTables/战斗配置_新角色示例.xlsx", example, ConfigImportService.Adapter.Schemas);
            ConfigWorkbookReferences.Enrich("ConfigTables/战斗配置_新角色示例.xlsx", example, exampleIndex);
            var p = ConfigImportService.Preview("ConfigTables/战斗配置_新角色示例.xlsx", root);
            File.WriteAllText("Temp/ContentAuthoring/example.json", Newtonsoft.Json.JsonConvert.SerializeObject(new { p.IsValid, updates = p.Updates.Count, messages = p.Messages.Select(m => m.ToString()) }, Newtonsoft.Json.Formatting.Indented));
        }
        File.WriteAllText("Temp/ContentAuthoring/workbooks.json", Newtonsoft.Json.JsonConvert.SerializeObject(messages.Select(m => m.ToString()), Newtonsoft.Json.Formatting.Indented));
        foreach (var path in new[] { "ConfigTables/战斗配置_内容登记_当前资产.xlsx", "ConfigTables/战斗配置_内容登记.xlsx" })
        {
            var preview = ConfigImportService.Preview(path, root);
            File.WriteAllText("Temp/ContentAuthoring/" + Path.GetFileNameWithoutExtension(path) + ".json", Newtonsoft.Json.JsonConvert.SerializeObject(new { preview.IsValid, updates = preview.Updates.Count, messages = preview.Messages.Select(m => m.ToString()) }, Newtonsoft.Json.Formatting.Indented));
        }
    }
    private static readonly List<string> passed = new();
    private static void Check(bool condition, string name)
    { if (!condition) throw new InvalidOperationException("FAILED: " + name); passed.Add(name); }
    [MenuItem("Tools/Battle/Verify Content Authoring")]
    public static void Run()
    {
        passed.Clear(); Directory.CreateDirectory("Temp/ContentAuthoring");
        try
        {
            ImportChecks(); ReactionChecks(); LegacyTalentChecks(); EdgeChecks();
            File.WriteAllText("Temp/ContentAuthoring/results.json", Newtonsoft.Json.JsonConvert.SerializeObject(new { time = DateTimeOffset.Now, count = passed.Count, passed }, Newtonsoft.Json.Formatting.Indented));
            Debug.Log("Content authoring verification passed: " + passed.Count);
        }
        catch (Exception e)
        {
            File.WriteAllText("Temp/ContentAuthoring/results.json", Newtonsoft.Json.JsonConvert.SerializeObject(new { time = DateTimeOffset.Now, count = passed.Count, passed, error = e.ToString() }, Newtonsoft.Json.Formatting.Indented)); throw;
        }
    }
    private static ConfigRow R(string sheet, params object[] values)
    { var d = new Dictionary<string, object>(); for (int n = 0; n < values.Length; n += 2) d[(string)values[n]] = values[n + 1]; return ConfigRow.Create(sheet, d); }
    private static void ImportChecks()
    {
        const string root = "Assets/__ContentAuthoringVerification";
        if (AssetDatabase.IsValidFolder(root)) throw new InvalidOperationException("临时验证目录已存在，请先检查旧验证结果");
        AssetDatabase.CreateFolder("Assets", "__ContentAuthoringVerification");
        string backup = null; var extraBackups = new List<string>();
        try
        {
            var catalog = ScriptableObject.CreateInstance<UnitCatalog>(); AssetDatabase.CreateAsset(catalog, root + "/Units.asset");
            var items = ScriptableObject.CreateInstance<ItemCatalog>(); AssetDatabase.CreateAsset(items, root + "/Items.asset");
            var adapter = new ContentConfigTableAdapter(root); var messages = new List<ImportMessage>(); var index = new ConfigAssetIndex(root, messages);
            var data = adapter.Export(index, messages);
            var unit = R("Units", "unitId", "__content_test", "name", "配置验证角色", "unitType", UnitTableKind.Ally, "element", ElementType.Ice, "path", PathType.Hunt,
                "maxHealth", 120f, "attack", 50f, "defence", 20f, "speed", 100f, "startEnergy", 0, "maxEnergy", 100, "growthId", "");
            data.Add(unit); BattleTableSchema.CompleteLegacyUnitColumns(data, index);
            unit.Values["growthId"] = "growth.__content_test";
            var growth = R("CharacterGrowth");
            var defaults = ScriptableObject.CreateInstance<CharacterGrowthConfig>();
            foreach (var column in adapter.Schemas.Single(s => s.Name == "CharacterGrowth").Columns)
                growth.Values[column.Name] = column.Name == "growthId" ? "growth.__content_test" : BattleTableSchema.ReadField(defaults, column.AssetField) ?? "";
            Object.DestroyImmediate(defaults);
            foreach (string field in new[] { "characterExperience", "characterAscension", "skillMaterial", "shardItem" }) growth.Values[field] = "__content_test.material";
            data.Add(growth);
            for (int stage = 0; stage < 7; stage++) data.Add(R("CharacterGrowthStages", "growthId", "growth.__content_test", "stage", stage, "skillCap", stage + 1, "ascensionCost", stage == 6 ? 0 : 2));
            for (int rank = 1; rank <= 5; rank++) data.Add(R("CharacterRanks", "growthId", "growth.__content_test", "rank", rank, "shardCost", rank * 10));
            data.Add(R("Skills", "skillId", 198765401, "name", "验证普攻", "kind", SkillKind.Basic, "description", "走过去攻击一次"));
            data.Add(R("UnitSkills", "unitId", "__content_test", "skillId", 198765401, "role", UnitSkillRole.Normal, "order", 0));
            data.Add(R("Talents", "talentId", "__content_test.passive", "name", "任意新名称", "description", "仅登记，不解析中文"));
            data.Add(R("UnitTalents", "unitId", "__content_test", "talentId", "__content_test.passive", "order", 0, "unlockLevel", 1));
            data.Add(R("Materials", "itemId", "__content_test.material", "name", "验证材料", "description", "", "rarity", ItemRarity.Common, "useKind", ItemUseKind.CharacterExperience, "effectValue", 100f, "effectRatio", 0f, "requiresTarget", true));
            string path = "Temp/ContentAuthoring/new.xlsx"; ConfigWorkbook.Write(path, data, adapter.Schemas);
            var plan = ConfigImportService.Preview(path, root, adapter);
            Check(plan.IsValid, "new actor/skill/talent/material registrations validate: " + string.Join(";", plan.Messages.Where(m => m.Kind == ImportMessageKind.Error)));
            backup = ConfigImportService.Apply(plan);
            var u = catalog.FindById("__content_test");
            Check(u != null && u.BaseStats.Health == 120, "new actor registered with owned BaseStats");
            Check(u.growth != null && u.growth.shardItem == "__content_test.material", "same-batch growth/material references resolve");
            var skill = u.skills.Single(); var talent = u.Talents.Single().Talent;
            Check(skill.IsAuthoringDraft && skill.effectConfigs.Count == 0, "new skill starts empty and draft");
            Check(talent.IsDraft && talent.Id == "__content_test.passive", "new talent needs no character enum");
            Check(items.items.Single().id == "__content_test.material", "material appended to correct catalog");
            var prefab = new GameObject("VerificationModel");
            try { u.prefab = PrefabUtility.SaveAsPrefabAsset(prefab, root + "/Model.prefab"); } finally { Object.DestroyImmediate(prefab); }
            u.icon = null; skill.effectConfigs.Add(new EffectConfig { key = "content.hit", effectType = EffectType.Damage, value = 2, scaleStat = StatType.Attack });
            skill.energyCost = 17; skill.targetRule = TargetRule.Spread; skill.SetAuthoringInfo(skill.DesignDescription, false);
            var so = new SerializedObject(talent); var rules = so.FindProperty("rules"); rules.arraySize = 1;
            BattleTalentMigration.Set(rules.GetArrayElementAtIndex(0), "key", "authored-rule"); so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(skill); EditorUtility.SetDirty(talent); EditorUtility.SetDirty(u); AssetDatabase.SaveAssets();
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(u)); string talentJson = EditorJsonUtility.ToJson(talent);
            data.Rows("Skills")[0].Values["name"] = "改名普攻"; data.Rows("Skills")[0].Values["description"] = "新描述";
            unit.Values["attack"] = 65f; ConfigWorkbook.Write(path, data, adapter.Schemas);
            plan = ConfigImportService.Preview(path, root, adapter); Check(plan.IsValid, "metadata changes validate: " + string.Join(";", plan.Messages.Where(m => m.Kind == ImportMessageKind.Error)));
            extraBackups.Add(ConfigImportService.Apply(plan));
            Check(skill.Name == "改名普攻" && skill.DesignDescription == "新描述", "Excel updates skill metadata");
            Check(skill.energyCost == 17 && skill.targetRule == TargetRule.Spread && skill.effectConfigs.Single().value == 2 && !skill.IsAuthoringDraft, "Unity skill rules retained");
            Check(EditorJsonUtility.ToJson(talent) == talentJson && u.prefab != null && AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(u)) == guid, "talent rules/model/GUID retained");
            Check(u.BaseStats.Attack == 65, "Excel updates base stats");
            plan = ConfigImportService.Preview(path, root, adapter); Check(plan.IsValid && plan.Updates.Count == 0, "same workbook second import is no-op");
            var freshIndex = new ConfigAssetIndex(root, new List<ImportMessage>());
            foreach (var recipe in new[] { ConfigRecipe.SingleDamage, ConfigRecipe.NewUnit, ConfigRecipe.CopySkill, ConfigRecipe.CopyUnit })
            {
                var request = new ConfigBatchRequest { Recipe = recipe, SourceId = recipe == ConfigRecipe.CopySkill ? "198765401" : "__content_test", NamePrefix = "复制验证", UnitPrefix = "__copy", StartSkillId = 198765450, Kind = UnitTableKind.Ally };
                var batch = ConfigBatchAuthoring.Build(data, freshIndex, request);
                string batchPath = "Temp/ContentAuthoring/batch-" + recipe + ".xlsx"; ConfigWorkbook.Write(batchPath, batch, adapter.Schemas);
                var check = ConfigImportService.Preview(batchPath, root, adapter);
                Check(check.IsValid, "v3 batch " + recipe + " validates: " + string.Join(";", check.Messages.Where(m => m.Kind == ImportMessageKind.Error)));
                if (recipe == ConfigRecipe.CopyUnit) Check(batch.Rows("UnitTalents").Any(r => r.Id == "__copy1"), "batch preserves talent association");
            }
            var oldMessages = new List<ImportMessage>(); var legacyAdapter = new BattleConfigTableAdapter(root);
            var oldData = legacyAdapter.Export(freshIndex, oldMessages);
            var pendingSkill = ConfigRow.Create("Skills", oldData.Rows("Skills")[0].Values);
            pendingSkill.Values["skillId"] = 198765480; pendingSkill.Values["name"] = "未导入技能"; oldData.Add(pendingSkill);
            string oldPath = "Temp/ContentAuthoring/old.xlsx", upgradedPath = "Temp/ContentAuthoring/upgraded.xlsx";
            ConfigWorkbook.Write(oldPath, oldData, legacyAdapter.Schemas);
            using (var doc = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(oldPath, true))
            {
                var sheet = doc.WorkbookPart.Workbook.Sheets.Elements<DocumentFormat.OpenXml.Spreadsheet.Sheet>().Single(s => s.Name == "Meta");
                var ws = (DocumentFormat.OpenXml.Packaging.WorksheetPart)doc.WorkbookPart.GetPartById(sheet.Id);
                var version = ws.Worksheet.Descendants<DocumentFormat.OpenXml.Spreadsheet.Cell>().Single(c => c.CellReference == "B3");
                version.InlineString = new DocumentFormat.OpenXml.Spreadsheet.InlineString(new DocumentFormat.OpenXml.Spreadsheet.Text("2")); ws.Worksheet.Save();
            }
            var upgradeMessages = ContentWorkbookUpgrade.Upgrade(oldPath, upgradedPath, root);
            Check(!upgradeMessages.Any(m => m.Kind == ImportMessageKind.Error), "old workbook upgrades without changing original");
            var upgraded = adapter.Parse(upgradedPath, new List<ImportMessage>());
            Check(upgraded.Rows("Skills").Any(r => r.Get<int>("skillId") == 198765480 && r.Get<string>("name") == "未导入技能"), "upgrade retains not-yet-imported skill row");
            Check(upgraded.Rows("SkillEffects").Count == 0 && skill.effectConfigs.Single().value == 2, "upgrade removes Excel behavior ownership, preserves authored skill");
            data.Rows("Skills")[0].Values["name"] = "rollback"; ConfigWorkbook.Write(path, data, adapter.Schemas);
            plan = ConfigImportService.Preview(path, root, adapter); ConfigImportService.AfterWriteForVerification = _ => throw new IOException("simulated");
            bool failed = false; try { ConfigImportService.Apply(plan); } catch (InvalidOperationException) { failed = true; } finally { ConfigImportService.AfterWriteForVerification = null; }
            skill = AssetDatabase.LoadAssetAtPath<SkillConfig>(AssetDatabase.GetAssetPath(skill));
            Check(failed && skill.Name == "改名普攻", "failed writes restore existing assets");
            data.Rows("UnitSkills")[0].Values["skillId"] = 198765499; ConfigWorkbook.Write(path, data, adapter.Schemas);
            Check(!ConfigImportService.Preview(path, root, adapter).IsValid, "unknown skill reference rejected");
            data.Rows("UnitSkills")[0].Values["skillId"] = 198765401;
            data.Add(ConfigRow.Create("Skills", data.Rows("Skills")[0].Values)); ConfigWorkbook.Write(path, data, adapter.Schemas);
            Check(!ConfigImportService.Preview(path, root, adapter).IsValid, "duplicate skill identity rejected");
        }
        finally
        {
            ConfigImportService.AfterWriteForVerification = null;
            foreach (string b in extraBackups.AsEnumerable().Reverse()) ConfigImportService.Restore(b);
            if (backup != null) ConfigImportService.Restore(backup);
            AssetDatabase.DeleteAsset(root);
        }
    }
    private static BattleUnit Unit(Faction side, int pos, SkillConfig skill, int speed = 100) => new()
    { displayName = side + " " + pos, faction = side, pos = pos, tieBreaker = pos + (side == Faction.Enemy ? 10 : 0), speed = speed,
        maxHealth = 1000, currentHealth = 1000, attack = 100, defence = 0, maxEnergy = 100, skills = new() { skill } };
    private static void ReactionChecks()
    {
        var basic = ScriptableObject.CreateInstance<SkillConfig>(); var follow = ScriptableObject.CreateInstance<SkillConfig>(); var talent = ScriptableObject.CreateInstance<BattleTalentConfig>();
        basic.id = 1; basic.Name = "test"; basic.targetSide = TargetSide.OtherSide; basic.effectConfigs = new() { new() { effectType = EffectType.Damage, value = .1f, scaleStat = StatType.Attack } };
        follow.id = 2; follow.Name = "follow"; follow.kind = SkillKind.Skill; follow.targetSide = TargetSide.OtherSide; follow.effectConfigs = new() { new() { effectType = EffectType.Damage, value = .1f, scaleStat = StatType.Attack } };
        try
        {
            talent.InitializeIdentity("arbitrary.new.talent", "计数追击", "");
            var so = new SerializedObject(talent); var states = so.FindProperty("states"); states.arraySize = 1;
            var st = states.GetArrayElementAtIndex(0); BattleTalentMigration.Set(st, "key", "charge"); BattleTalentMigration.Set(st, "capacity", 5);
            var rules = so.FindProperty("rules"); rules.arraySize = 2;
            var r = rules.GetArrayElementAtIndex(0);
            BattleTalentMigration.Set(r, "key", "gain"); BattleTalentMigration.Set(r, "trigger", (int)TalentTrigger.AttackEnd); BattleTalentMigration.Set(r, "chance", 1f);
            var ops = r.FindPropertyRelative("operations"); ops.arraySize = 1; var op = ops.GetArrayElementAtIndex(0);
            BattleTalentMigration.Set(op, "kind", (int)TalentOperationKind.AddState); BattleTalentMigration.Set(op, "state", "charge"); BattleTalentMigration.Set(op, "number.multiplier", 1f);
            r = rules.GetArrayElementAtIndex(1); BattleTalentMigration.Set(r, "key", "follow"); BattleTalentMigration.Set(r, "trigger", (int)TalentTrigger.StateChanged); BattleTalentMigration.Set(r, "chance", 1f);
            var any = r.FindPropertyRelative("any"); any.arraySize = 1; var all = any.GetArrayElementAtIndex(0).FindPropertyRelative("all"); all.arraySize = 1;
            var c = all.GetArrayElementAtIndex(0); BattleTalentMigration.Set(c, "number.source", (int)TalentValueSource.State); BattleTalentMigration.Set(c, "number.state", "charge"); BattleTalentMigration.Set(c, "number.multiplier", 1f); BattleTalentMigration.Set(c, "value", 1f);
            ops = r.FindPropertyRelative("operations"); ops.arraySize = 2; op = ops.GetArrayElementAtIndex(0);
            BattleTalentMigration.Set(op, "kind", (int)TalentOperationKind.ConsumeState); BattleTalentMigration.Set(op, "state", "charge"); BattleTalentMigration.Set(op, "number.multiplier", 1f);
            op = ops.GetArrayElementAtIndex(1); BattleTalentMigration.Set(op, "kind", (int)TalentOperationKind.FollowUp); BattleTalentMigration.Set(op, "target", (int)TalentTarget.Enemies); BattleTalentMigration.Set(op, "skill", follow);
            so.ApplyModifiedPropertiesWithoutUndo(); talent.AuthoringComplete = true;
            Check(!BattleContentChecks.Talent(talent).Any(), "composed talent validates");
            var a = Unit(Faction.OurSide, 0, basic, 110); var b = Unit(Faction.OurSide, 1, basic); var enemy = Unit(Faction.Enemy, 0, basic, 90);
            a.SetTalentAssets(new[] { talent }); b.SetTalentAssets(new[] { talent });
            var flow = new BattleFlow(new[] { a, b, enemy }); flow.Ready();
            var result = flow.TryExecute(new BattleAction { caster = a, skill = basic, mainTarget = enemy });
            Check(result.Succeeded && flow.HasQueuedActions, "attack accumulates state and queues follow-up");
            Check(flow.Reactions.State(a, talent, "charge") == 0 && flow.Reactions.State(b, talent, "charge") == 0, "shared config has isolated owner state");
            Check(enemy.currentHealth == 990, "queued follow-up not executed inside parent action");
            Check(flow.TryTakeQueuedAction(out var request), "follow-up available at scheduling boundary");
            Check(flow.TryExecute(request).Succeeded, "composed follow-up accepted without legacy talentAction"); flow.CompleteRequest(request);
            Check(!flow.HasQueuedActions && enemy.currentHealth == 980, "cause chain prevents self-recursive follow-up");
            var draft = ScriptableObject.CreateInstance<SkillConfig>();
            try { draft.SetAuthoringInfo("", true); a.skills.Add(draft); Check(!flow.ValidateAction(new BattleAction { caster = a, skill = draft }).IsValid, "draft skill cannot execute"); } finally { Object.DestroyImmediate(draft); }
            Check(flow.Reactions.Trace.Count > 0, "reaction decisions and state changes traced");
            var c1 = Unit(Faction.OurSide, 0, basic, 110); var e1 = Unit(Faction.Enemy, 0, basic, 90);
            c1.SetTalentAssets(new[] { talent }); var cancelled = new BattleFlow(new[] { c1, e1 }); cancelled.Ready();
            cancelled.TryExecute(new BattleAction { caster = c1, skill = basic, mainTarget = e1 });
            var pending = cancelled.Scheduler.Pending.Single();
            Check(cancelled.CancelQueuedAction(pending.RequestId) && cancelled.Reactions.State(c1, talent, "charge") == 1, "cancel restores reserved charge");
        }
        finally { Object.DestroyImmediate(basic); Object.DestroyImmediate(follow); Object.DestroyImmediate(talent); }
    }
    private static BattleTalentConfig CounterTalent(TalentTrigger trigger, TalentRelation relation, TalentPeriod dedup = TalentPeriod.None, TalentPeriod reset = TalentPeriod.None)
    {
        var talent = ScriptableObject.CreateInstance<BattleTalentConfig>(); talent.InitializeIdentity("verification.counter", "验证计数", "");
        var so = new SerializedObject(talent); var states = so.FindProperty("states"); states.arraySize = 1;
        var state = states.GetArrayElementAtIndex(0); BattleTalentMigration.Set(state, "key", "n"); BattleTalentMigration.Set(state, "capacity", 100); BattleTalentMigration.Set(state, "reset", (int)reset);
        var rules = so.FindProperty("rules"); rules.arraySize = 1; var r = rules.GetArrayElementAtIndex(0);
        BattleTalentMigration.Set(r, "key", "count"); BattleTalentMigration.Set(r, "trigger", (int)trigger); BattleTalentMigration.Set(r, "relation", (int)relation); BattleTalentMigration.Set(r, "chance", 1f); BattleTalentMigration.Set(r, "maxTriggers", 1); BattleTalentMigration.Set(r, "deduplicate", (int)dedup);
        var ops = r.FindPropertyRelative("operations"); ops.arraySize = 1; var op = ops.GetArrayElementAtIndex(0);
        BattleTalentMigration.Set(op, "kind", (int)TalentOperationKind.AddState); BattleTalentMigration.Set(op, "state", "n"); BattleTalentMigration.Set(op, "number.multiplier", 1f);
        so.ApplyModifiedPropertiesWithoutUndo(); talent.AuthoringComplete = true; return talent;
    }
    private static void EdgeChecks()
    {
        var skill = ScriptableObject.CreateInstance<SkillConfig>(); var hit = CounterTalent(TalentTrigger.Damage, TalentRelation.Self, TalentPeriod.Attack);
        var attack = CounterTalent(TalentTrigger.AttackEnd, TalentRelation.Self); var heal = CounterTalent(TalentTrigger.Heal, TalentRelation.Self);
        var turn = CounterTalent(TalentTrigger.ActionEnd, TalentRelation.Self); var wave = CounterTalent(TalentTrigger.WaveStart, TalentRelation.Self);
        try
        {
            skill.id = 1; skill.targetSide = TargetSide.OtherSide; skill.effectConfigs = new()
            { new() { effectType = EffectType.Damage, scaleStat = StatType.Attack, value = .1f }, new() { effectType = EffectType.Damage, scaleStat = StatType.Attack, value = .1f } };
            var a = Unit(Faction.OurSide, 0, skill, 110); var enemy = Unit(Faction.Enemy, 0, skill, 90);
            a.SetTalentAssets(new[] { attack }); enemy.SetTalentAssets(new[] { hit }); enemy.shield = 100;
            var flow = new BattleFlow(new[] { a, enemy }); flow.Ready(); flow.TryExecute(new BattleAction { caster = a, skill = skill, mainTarget = enemy });
            Check(enemy.currentHealth == 1000 && enemy.shield == 80 && flow.Reactions.State(enemy, hit, "n") == 1, "shield-only multi-hit fires received attack once per group");
            Check(flow.Reactions.State(a, attack, "n") == 1, "multi-hit default is one attack");
            skill.effectConfigs[1].attackGroup = 1;
            a = Unit(Faction.OurSide, 0, skill, 110); enemy = Unit(Faction.Enemy, 0, skill, 90); a.SetTalentAssets(new[] { attack }); enemy.SetTalentAssets(new[] { hit });
            flow = new BattleFlow(new[] { a, enemy }); flow.Ready(); flow.TryExecute(new BattleAction { caster = a, skill = skill, mainTarget = enemy });
            Check(flow.Reactions.State(a, attack, "n") == 2 && flow.Reactions.State(enemy, hit, "n") == 2, "explicit attack groups split counts");
            skill.targetSide = TargetSide.OurSide; skill.effectConfigs = new() { new() { effectType = EffectType.Heal, scaleStat = StatType.Attack, value = .1f } };
            a = Unit(Faction.OurSide, 0, skill, 110); enemy = Unit(Faction.Enemy, 0, skill, 90); a.SetTalentAssets(new[] { heal });
            flow = new BattleFlow(new[] { a, enemy }); flow.Ready(); flow.TryExecute(new BattleAction { caster = a, skill = skill, mainTarget = a });
            Check(flow.Reactions.State(a, heal, "n") == 0, "full-health zero healing does not trigger effective heal");
            var so = new SerializedObject(turn); var r = so.FindProperty("rules").GetArrayElementAtIndex(0); BattleTalentMigration.Set(r, "limitPeriod", (int)TalentPeriod.OwnerTurn); so.ApplyModifiedPropertiesWithoutUndo();
            a = Unit(Faction.OurSide, 0, skill, 110); enemy = Unit(Faction.Enemy, 0, skill, 90); a.SetTalentAssets(new[] { turn, wave });
            flow = new BattleFlow(new[] { a, enemy }); flow.Ready(); flow.TryExecute(new BattleAction { caster = a, skill = skill, mainTarget = a });
            Check(flow.Reactions.State(a, wave, "n") == 1, "battle initial wave event fires once");
            // A scripted/free action is not a normal turn and must not renew quota.
            var free = flow.Scheduler.CreateImmediate(new BattleAction { caster = a, skill = skill, mainTarget = a }, BattleActionOrigin.Scripted, BattleActionExecutionPolicy.FreeAction);
            flow.TryExecute(free);
            Check(flow.Reactions.State(a, turn, "n") == 1, "free action does not reset owner-turn quota");
            flow.AddUnits(new[] { Unit(Faction.Enemy, 1, skill, 80) }); flow.TryExecute(free);
            Check(flow.Reactions.State(a, wave, "n") == 2, "new wave event delivered in next recorded action");
            var invalid = new SerializedObject(hit); BattleTalentMigration.Set(invalid.FindProperty("rules").GetArrayElementAtIndex(0).FindPropertyRelative("operations").GetArrayElementAtIndex(0), "state", "unknown"); invalid.ApplyModifiedPropertiesWithoutUndo();
            bool rejected = false; try { hit.Validate(); } catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "invalid configured state rejected before execution");
        }
        finally { foreach (var o in new Object[] { skill, hit, attack, heal, turn, wave }) Object.DestroyImmediate(o); }
    }
    private static void LegacyTalentChecks()
    {
        foreach (var type in new[] { CharacterTalent.Aegis, CharacterTalent.Verdant, CharacterTalent.VoltHunt, CharacterTalent.FrostNova, CharacterTalent.UmbralHex, CharacterTalent.AstralChord })
        {
            string[] guids = AssetDatabase.FindAssets("t:BattleTalentConfig", new[] { "Assets/Config" });
            var config = guids.Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<BattleTalentConfig>).FirstOrDefault(t => t.Id == "talent." + type);
            if (config == null) continue;
            Check(!config.IsDraft && !BattleContentChecks.Talent(config).Any(), type + " migrated rule complete");
            var skill = ScriptableObject.CreateInstance<SkillConfig>(); var buff = ScriptableObject.CreateInstance<BuffConfig>();
            try
            {
                skill.id = 1; skill.Name = "verification"; skill.kind = SkillKind.Skill; skill.targetSide = TargetSide.OtherSide;
                skill.effectConfigs = new() { new() { effectType = EffectType.Damage, value = .1f, scaleStat = StatType.Attack } };
                var owner = Unit(Faction.OurSide, 0, skill, 110); var ally = Unit(Faction.OurSide, 1, skill); var enemy = Unit(Faction.Enemy, 0, skill, 90); var enemy2 = Unit(Faction.Enemy, 1, skill, 80);
                owner.defence = 100; owner.SetTalentAssets(new[] { config }); ally.currentHealth = 500;
                if (type == CharacterTalent.Verdant)
                { skill.targetSide = TargetSide.OurSide; skill.effectConfigs = new() { new() { effectType = EffectType.Heal, value = 1, scaleStat = StatType.Attack } }; }
                if (type == CharacterTalent.VoltHunt) enemy.currentHealth = 1;
                if (type == CharacterTalent.FrostNova) skill.targetRule = TargetRule.AoE;
                if (type == CharacterTalent.UmbralHex)
                { buff.id = 98765; buff.Name = "debuff"; buff.isDebuff = true; buff.durationTimes = 2; buff.maxStack = 1; skill.effectConfigs = new() { new() { effectType = EffectType.ApplyBuff, buff = buff, buffId = buff.id, stack = 1, buffValueMultiplier = 1 } }; }
                if (type == CharacterTalent.AstralChord)
                { skill.targetSide = TargetSide.OurSide; skill.effectConfigs = new() { new() { effectType = EffectType.Heal, value = 1, scaleStat = StatType.Attack } }; }
                var flow = new BattleFlow(new[] { owner, ally, enemy, enemy2 }); flow.Ready();
                Check(flow.TryExecute(new BattleAction { caster = owner, skill = skill, mainTarget = skill.targetSide == TargetSide.OurSide ? ally : enemy }).Succeeded, type + " action resolves");
                Check(type switch
                {
                    CharacterTalent.Aegis => ally.shield == 30,
                    CharacterTalent.Verdant => ally.buffs.Any(b => b.config.Name == "春风庇护"),
                    CharacterTalent.VoltHunt => owner.currentEnergy == 10,
                    CharacterTalent.FrostNova => flow.HasQueuedActions,
                    CharacterTalent.UmbralHex => owner.currentEnergy == 5,
                    CharacterTalent.AstralChord => ally.currentEnergy == 5,
                    _ => false
                }, type + " expected migrated behavior");
                Check(flow.LastResolution.Record.Effects.Count > 0, type + " changes recorded");
                flow.CancelQueuedActions();
            }
            finally { Object.DestroyImmediate(skill); Object.DestroyImmediate(buff); }
        }
    }
}
