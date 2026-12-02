using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Battle.Editor.ConfigImport;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Game.Characters;
using Game.Inventory;
using TapTap21.SaveSystem.dyh;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.EditorTools
{
    /// <summary>Explicit, one-shot roster registration. Never writes merely because scripts reload.</summary>
    [InitializeOnLoad]
    public static class MnbqRosterAuthoring
    {
        private const string Root = "Temp/MnbqRoster";
        private sealed class MemoryStore : IPlayerProfileStore
        {
            public bool TrySave(PlayerProfileData profile, out string reason) { reason = null; return true; }
        }
        private sealed class Entry
        {
            internal readonly string Id, Name, Resource;
            internal readonly ElementType Element;
            internal readonly PathType Path;
            internal readonly float Hp, Atk, Def, Spd;
            internal readonly StatType Primary;
            internal Entry(string id, string name, string resource, ElementType element, PathType path,
                float hp, float atk, float def, float spd, StatType primary = StatType.Attack)
            { Id = id; Name = name; Resource = resource; Element = element; Path = path; Hp = hp; Atk = atk; Def = def; Spd = spd; Primary = primary; }
        }
        private static readonly Entry[] Entries =
        {
            new("Raphael Dax_Green Dual Blades", "拉斐尔·戴克斯", "拉斐尔·戴克斯_绿色双刃", ElementType.Wind, PathType.Hunt, 135, 78, 20, 115),
            new("Yuexueming_Ice Two-Handed Sword", "月雪命", "海因里希·昆哈特_冰双手剑", ElementType.Ice, PathType.Hunt, 145, 82, 22, 106),
            new("Heinrich Kunhardt_Blood Red Dual Blades", "海因里希·昆哈特", "月言命_血红双刃", ElementType.Fire, PathType.Destruction, 165, 75, 24, 102),
            new("Alice_Scythe", "爱丽丝", "爱丽丝_镰刀", ElementType.Imaginary, PathType.Destruction, 155, 80, 22, 108),
            new("Emilio Sweetride_Greatsword", "艾米莉欧·史维特莱德", "艾米莉欧·史维特莱德_巨剑", ElementType.Quantum, PathType.Destruction, 180, 76, 28, 96),
            new("Vera Valkyrie_Warhammer", "薇拉·瓦尔基里", "薇拉·瓦尔基里_重锤", ElementType.Physical, PathType.Preservation, 200, 42, 45, 98, StatType.Defence),
            new("Takahashi Akira_Electric Guitar", "高崎明良", "高崎明良_电吉他", ElementType.Lightning, PathType.Nihility, 155, 65, 26, 110),
            new("Bird Girl_Flight Wings", "鸟娘", "鸟娘_飞行翅膀", ElementType.Fire, PathType.Harmony, 175, 48, 30, 116, StatType.Health)
        };
        static MnbqRosterAuthoring() => EditorApplication.update += Poll;
        private static void Poll()
        {
            string request = Root + "/request.txt";
            if (!File.Exists(request) || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode && File.ReadAllText(request).Trim() != "grant") return;
            string command = File.ReadAllText(request).Trim(); File.Delete(request);
            try
            {
                if (command == "apply") Apply();
                else if (command == "verify") VerifyAndReport();
                else if (command == "sync-reference") SyncReference();
                else if (command == "grant") GrantToCurrentPlayer();
                else throw new InvalidOperationException("Unknown roster authoring request: " + command);
            }
            catch (Exception e) { Directory.CreateDirectory(Root); File.WriteAllText(Root + "/error.txt", e.ToString()); Debug.LogException(e); }
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        [MenuItem("Tools/MNBQ Characters/Grant Planned Roster To Current Player")]
        public static void GrantToCurrentPlayer()
        {
            var config = Resources.Load<PlayerRuntimeConfig>("Bootstrap/PlayerRuntimeConfig");
            Require(config != null, "Missing player runtime configuration.");
            var store = new PlayerProfileStore(config.saveSlot);
            var loaded = store.Load();
            Require(loaded.Success && !loaded.UsedBackup, "Current profile must load normally; no reset or backup fallback will be overwritten.");
            var before = loaded.Data.Copy();
            string slot = Path.Combine(Application.persistentDataPath, "Saves", config.saveSlot);
            string backup = "ConfigImportBackups/RosterGrant-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            Directory.CreateDirectory(backup);
            foreach (string file in Directory.GetFiles(slot)) File.Copy(file, Path.Combine(backup, Path.GetFileName(file)));
            CharacterProgressionService service;
            if (EditorApplication.isPlaying)
            {
                var runtime = PlayerRuntime.Instance;
                Require(runtime != null && runtime.IsReady, "Live player runtime is not ready.");
                service = runtime.Characters;
            }
            else
            {
                var inventory = new InventoryService(config.items, false);
                Require(inventory.TryRestore(before.inventory, out string reason, false), reason);
                var profiles = new PlayerProfileCoordinator(store, before, inventory.Revision);
                service = new CharacterProgressionService(config.units, config.items, inventory, before.roster, profiles);
            }
            var added = new List<string>(); var skipped = new List<string>();
            foreach (var e in Entries)
            {
                if (service.GetCharacter(e.Id) != null) { skipped.Add(e.Id); continue; }
                var preview = service.Preview(new CharacterRequest { operation = CharacterOperation.Acquire, unitId = e.Id });
                Require(preview.Success, e.Name + ": " + preview.Message);
                Require(service.TryCommit(preview, out string reason), e.Name + ": " + reason);
                added.Add(e.Id);
            }
            var after = store.Load(); Require(after.Success, "Saved profile reload failed.");
            foreach (var e in Entries)
                Require(after.Data.roster.characters.Count(c => c.unitId == e.Id) == 1, "Saved ownership not unique: " + e.Id);
            if (!EditorApplication.isPlaying)
            {
                Require(JsonUtility.ToJson(before.inventory) == JsonUtility.ToJson(after.Data.inventory), "Inventory unexpectedly changed.");
                Require(JsonUtility.ToJson(before.battle) == JsonUtility.ToJson(after.Data.battle), "Battle progress unexpectedly changed.");
                foreach (var character in before.roster.characters)
                    Require(JsonUtility.ToJson(character) == JsonUtility.ToJson(after.Data.roster.characters.Single(c => c.unitId == character.unitId)), "Existing character progress changed: " + character.unitId);
            }
            Directory.CreateDirectory(Root);
            File.WriteAllText(Root + "/grant.json", Newtonsoft.Json.JsonConvert.SerializeObject(new
            { finished = DateTimeOffset.Now, config.saveSlot, slot, backup, added, skipped, ownedCount = after.Data.roster.characters.Count, verifiedReload = true }, Newtonsoft.Json.Formatting.Indented));
            Debug.Log("Roster granted and saved: " + added.Count + "; already owned: " + skipped.Count);
        }
        private static ConfigRow Row(string sheet, params object[] values)
        {
            var row = new ConfigRow { Sheet = sheet };
            for (int i = 0; i < values.Length; i += 2) row.Values[(string)values[i]] = values[i + 1];
            return row;
        }
        private static void Errors(IEnumerable<ImportMessage> messages)
        { Require(!messages.Any(m => m.Kind == ImportMessageKind.Error), string.Join("\n", messages.Where(m => m.Kind == ImportMessageKind.Error))); }
        private static ConfigTableData Batch(ConfigAssetIndex index, ConfigTableData workbook)
        {
            var adapter = ConfigImportService.Adapter;
            var messages = new List<ImportMessage>();
            var exported = adapter.Export(index, messages); Errors(messages);
            var batch = new ConfigTableData(); batch.Metadata["formatVersion"] = "3";
            foreach (var schema in adapter.Schemas) batch.MutableRows(schema.Name);
            var template = exported.Rows("Units").Single(r => r.Id == "Seraino");
            var growth = exported.Rows("CharacterGrowth").Single(r => r.Id == "growth.Seraino");
            var occupied = new HashSet<int>(index.Skills.Keys.Concat(workbook.Rows("Skills").Select(r => r.Get<int>("skillId"))));
            int next = 3001;
            foreach (var e in Entries)
            {
                Require(!index.Units.ContainsKey(e.Id), "Character already exists; verify instead of rebuilding: " + e.Id);
                Require(!workbook.Rows("Units").Any(r => r.Id == e.Id), "Character already registered in workbook: " + e.Id);
                string gid = "growth." + e.Id, shard = "shard_" + e.Id;
                var u = ConfigRow.Create("Units", template.Values);
                u.Values["unitId"] = e.Id; u.Values["name"] = e.Name; u.Values["unitType"] = UnitTableKind.Ally;
                u.Values["element"] = e.Element; u.Values["path"] = e.Path; u.Values["maxHealth"] = e.Hp;
                u.Values["attack"] = e.Atk; u.Values["defence"] = e.Def; u.Values["speed"] = e.Spd;
                u.Values["growthId"] = gid; u.Values["startEnergy"] = 0; u.Values["maxEnergy"] = 100;
                foreach (string c in new[] { "breakEffect", "breakEfficiencyBonus", "physicalDamageBonus", "fireDamageBonus", "iceDamageBonus", "lightningDamageBonus", "windDamageBonus", "quantumDamageBonus", "imaginaryDamageBonus" }) u.Values[c] = 0f;
                u.Values["critRate"] = .05f; u.Values["critDamage"] = .5f; batch.Add(u);
                var g = ConfigRow.Create("CharacterGrowth", growth.Values);
                g.Values["growthId"] = gid; g.Values["shardItem"] = shard; g.Values["primaryStat"] = e.Primary; batch.Add(g);
                foreach (string table in new[] { "CharacterGrowthStages", "CharacterRanks" })
                    foreach (var child in exported.Rows(table).Where(r => r.Id == "growth.Seraino"))
                    { var clone = ConfigRow.Create(table, child.Values); clone.Values["growthId"] = gid; batch.Add(clone); }
                batch.Add(Row("Materials", "itemId", shard, "name", e.Name + "碎片", "description", "用于" + e.Name + "升阶；重复获得该角色可转换为碎片。",
                    "rarity", index.Materials["shard_Seraino"].rarity, "useKind", ItemUseKind.None, "effectValue", 0f, "effectRatio", 0f, "requiresTarget", false));
                var labels = new[] { "普攻", "战技", "终结技" };
                for (int n = 0; n < 3; n++)
                {
                    while (occupied.Contains(next)) next++;
                    int id = next++; occupied.Add(id);
                    batch.Add(Row("Skills", "skillId", id, "name", e.Name + "·" + labels[n], "kind", (SkillKind)n,
                        "description", "待配置：" + e.Name + "的" + labels[n] + "。具体目标、消耗、效果和技能演出在Unity中配置。"));
                    batch.Add(Row("UnitSkills", "unitId", e.Id, "skillId", id, "role", UnitSkillRole.Normal, "order", n));
                }
            }
            return batch;
        }
        [MenuItem("Tools/MNBQ Characters/Register Planned Roster")]
        public static void Apply()
        {
            ConfigImportService.EnsureEditorReady(); Directory.CreateDirectory(Root);
            Require(!File.Exists(Root + "/applied.json"), "Roster already applied; use Verify Planned Roster.");
            var messages = new List<ImportMessage>(); var index = new ConfigAssetIndex("Assets/Config", messages); Errors(messages);
            string source = ConfigImportService.DefaultWorkbook;
            byte[] original = ConfigImportService.ReadWorkbookSnapshot(source); string originalHash = ConfigImportService.Hash(original);
            File.WriteAllBytes(Root + "/original.xlsx", original);
            var workbook = ConfigImportService.Adapter.Parse(Root + "/original.xlsx", messages); Errors(messages);
            foreach (var e in Entries)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Ally/" + e.Resource + ".prefab");
                Require(prefab != null, "Missing prefab: " + e.Resource);
                var sprites = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Character/Pictures/" + e.Resource + ".png").OfType<Sprite>().ToArray();
                Require(sprites.Length <= 1, "Ambiguous portrait sprite: " + e.Resource);
            }
            var protectedPaths = AssetDatabase.GetAllAssetPaths().Where(p => p.StartsWith("Assets/Config/") && (p.EndsWith(".asset") || p.EndsWith(".meta")))
                .Concat(new[] { "Assets/Prefabs/Ally/弓道娘_弓箭手.prefab", "Assets/Prefabs/Ally/弓道娘_弓箭手.prefab.meta" }).Where(File.Exists).Distinct().ToArray();
            var protectedHashes = protectedPaths.ToDictionary(p => p, ConfigImportService.FileHash);
            string backup = "ConfigImportBackups/MnbqRoster-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"); Directory.CreateDirectory(backup);
            File.WriteAllBytes(backup + "/Workbook.xlsx", original);
            foreach (string p in protectedPaths)
            { string dst = backup + "/" + p; Directory.CreateDirectory(Path.GetDirectoryName(dst)); File.Copy(p, dst); }
            File.WriteAllText(Root + "/baseline.json", Newtonsoft.Json.JsonConvert.SerializeObject(protectedHashes, Newtonsoft.Json.Formatting.Indented));
            var batch = Batch(index, workbook);
            ConfigWorkbook.Write(Root + "/batch.xlsx", batch, ConfigImportService.Adapter.Schemas);
            // Prepare the authoritative workbook before touching any business asset.
            string candidate = Root + "/candidate.xlsx"; File.WriteAllBytes(candidate, original);
            AppendWorkbook(candidate, batch);
            var mergedMessages = new List<ImportMessage>();
            var merged = ConfigImportService.Adapter.Parse(candidate, mergedMessages); Errors(mergedMessages);
            ConfigWorkbookReferences.Enrich(candidate, merged, index);
            var plan = ConfigImportService.Preview(Root + "/batch.xlsx", "Assets/Config");
            File.WriteAllText(Root + "/preview.txt", string.Join("\n\n", plan.Messages)); Errors(plan.Messages);
            Require(plan.IsValid && !plan.RequiresClearConfirmation, "Unexpected invalid or clearing import plan.");
            Require(ConfigWorkbookFiles.CurrentHash(source) == originalHash, "Workbook changed during preparation.");
            using (var probe = new FileStream(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            ConfigImportService.Apply(plan);
            var fresh = new ConfigAssetIndex("Assets/Config", new List<ImportMessage>());
            foreach (var e in Entries)
            {
                var u = fresh.Units[e.Id];
                u.prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Ally/" + e.Resource + ".prefab");
                u.icon = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Character/Pictures/" + e.Resource + ".png").OfType<Sprite>().SingleOrDefault();
                foreach (var skill in u.skills) { skill.element = e.Element; EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill); }
                EditorUtility.SetDirty(u); AssetDatabase.SaveAssetIfDirty(u);
            }
            var catalog = fresh.Catalog;
            ConfigWorkbookReferences.Enrich(candidate, merged, fresh);
            ConfigWorkbookFiles.Publish(candidate, source, originalHash);
            foreach (var p in protectedHashes)
                if (p.Key != AssetDatabase.GetAssetPath(catalog) && p.Key != AssetDatabase.GetAssetPath(fresh.Items))
                    Require(ConfigImportService.FileHash(p.Key) == p.Value, "Existing asset unexpectedly changed: " + p.Key);
            File.WriteAllText(Root + "/applied.json", Newtonsoft.Json.JsonConvert.SerializeObject(new { backup, ids = Entries.Select(e => e.Id), finished = DateTimeOffset.Now }, Newtonsoft.Json.Formatting.Indented));
            VerifyAndReport();
        }
        private static string CellText(WorkbookPart book, Cell cell)
        {
            if (cell == null) return "";
            if (cell.DataType?.Value == CellValues.SharedString) return book.SharedStringTablePart.SharedStringTable.Elements<SharedStringItem>().ElementAt(int.Parse(cell.CellValue.Text)).InnerText;
            return cell.DataType?.Value == CellValues.InlineString ? cell.InlineString.InnerText : cell.CellValue?.Text ?? "";
        }
        private static void SyncReference()
        {
            ConfigImportService.EnsureEditorReady();
            var messages = new List<ImportMessage>(); var index = new ConfigAssetIndex("Assets/Config", messages); Errors(messages);
            var unit = index.Units["Seraino"];
            string source = ConfigImportService.DefaultWorkbook, candidate = Root + "/reference-sync.xlsx";
            byte[] original = ConfigImportService.ReadWorkbookSnapshot(source); string hash = ConfigImportService.Hash(original);
            File.WriteAllBytes(candidate, original);
            using (var doc = SpreadsheetDocument.Open(candidate, true))
            {
                var book = doc.WorkbookPart;
                var sheet = book.Workbook.Sheets.Elements<Sheet>().Single(s => ConfigSheetNames.Matches(s.Name, "Units"));
                var ws = ((WorksheetPart)book.GetPartById(sheet.Id)).Worksheet; var rows = ws.GetFirstChild<SheetData>();
                var headers = rows.Elements<Row>().Single(r => r.RowIndex == 1).Elements<Cell>().ToDictionary(c => CellText(book, c), c => ConfigWorkbook.Letters(c.CellReference));
                var row = rows.Elements<Row>().Single(r => r.RowIndex >= 3 && CellText(book, r.Elements<Cell>().FirstOrDefault(c => ConfigWorkbook.Letters(c.CellReference) == headers["unitId"])) == unit.id);
                var current = ConfigImportService.Adapter.Export(index, messages).Rows("Units").Single(r => r.Id == unit.id);
                foreach (var field in headers)
                {
                    if (!current.Values.TryGetValue(field.Key, out object value)) continue;
                    string address = field.Value + row.RowIndex.Value;
                    var cell = row.Elements<Cell>().Single(c => c.CellReference == address);
                    cell.RemoveAllChildren();
                    if (value is int || value is float) { cell.DataType = CellValues.Number; cell.CellValue = new CellValue(BattleTableSchema.Text(value)); }
                    else { cell.DataType = CellValues.InlineString; cell.InlineString = new InlineString(new Text(BattleTableSchema.Text(value))); }
                }
                ws.Save(); doc.Save();
            }
            var parsed = ConfigImportService.Adapter.Parse(candidate, messages); Errors(messages);
            if (!parsed.Rows("UnitSkills").Any(r => r.Id == unit.id))
            {
                var links = new ConfigTableData();
                for (int i = 0; i < unit.skills.Count; i++)
                    links.Add(Row("UnitSkills", "unitId", unit.id, "skillId", unit.skills[i].id, "role", UnitSkillRole.Normal, "order", i));
                AppendWorkbook(candidate, links);
                parsed = ConfigImportService.Adapter.Parse(candidate, messages); Errors(messages);
            }
            ConfigWorkbookReferences.Enrich(candidate, parsed, index);
            ConfigWorkbookFiles.Publish(candidate, source, hash);
            var catalog = index.Catalog; var serialized = new SerializedObject(catalog); var list = serialized.FindProperty("units");
            bool seen = false;
            for (int i = 0; i < list.arraySize;)
            {
                if (list.GetArrayElementAtIndex(i).objectReferenceValue != unit) { i++; continue; }
                if (!seen) { seen = true; i++; continue; }
                int count = list.arraySize; list.DeleteArrayElementAtIndex(i); if (count == list.arraySize) list.DeleteArrayElementAtIndex(i);
            }
            serialized.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssetIfDirty(catalog);
            VerifyAndReport();
        }
        private static void AppendWorkbook(string path, ConfigTableData batch)
        {
            using var doc = SpreadsheetDocument.Open(path, true); var book = doc.WorkbookPart;
            foreach (var table in batch.Tables.Where(p => p.Value.Count > 0))
            {
                var sheet = book.Workbook.Sheets.Elements<Sheet>().Single(s => ConfigSheetNames.Matches(s.Name, table.Key));
                var part = (WorksheetPart)book.GetPartById(sheet.Id); var rows = part.Worksheet.GetFirstChild<SheetData>();
                var header = rows.Elements<Row>().Single(r => r.RowIndex == 1).Elements<Cell>().ToDictionary(c => CellText(book, c), c => new string(c.CellReference.Value.TakeWhile(char.IsLetter).ToArray()));
                uint n = rows.Elements<Row>().Select(r => r.RowIndex.Value).DefaultIfEmpty(2u).Max() + 1;
                var template = rows.Elements<Row>().FirstOrDefault(r => r.RowIndex >= 3);
                foreach (var record in table.Value)
                {
                    var row = new Row { RowIndex = n, Height = template?.Height?.Value ?? 24d, CustomHeight = true };
                    foreach (var field in header)
                    {
                        if (!record.Values.TryGetValue(field.Key, out object value)) continue;
                        var style = template?.Elements<Cell>().FirstOrDefault(c => c.CellReference.Value == field.Value + template.RowIndex.Value)?.StyleIndex;
                        var cell = new Cell { CellReference = field.Value + n, StyleIndex = style ?? 0u };
                        if (value is bool b) { cell.DataType = CellValues.Boolean; cell.CellValue = new CellValue(b ? "1" : "0"); }
                        else if (value is int || value is float || value is double) cell.CellValue = new CellValue(BattleTableSchema.Text(value));
                        else { cell.DataType = CellValues.InlineString; cell.InlineString = new InlineString(new Text(BattleTableSchema.Text(value)) { Space = SpaceProcessingModeValues.Preserve }); }
                        row.Append(cell);
                    }
                    rows.Append(row); n++;
                }
                var filter = part.Worksheet.GetFirstChild<AutoFilter>();
                if (filter != null) filter.Reference = "A2:" + ConfigWorkbook.Column(header.Count) + (n - 1);
                part.Worksheet.Save();
            }
            // Existing enum numeric values are preserved; extend the editable path dropdown.
            foreach (var sheet in book.Workbook.Sheets.Elements<Sheet>())
            {
                var ws = ((WorksheetPart)book.GetPartById(sheet.Id)).Worksheet;
                foreach (var validation in ws.Descendants<DataValidation>())
                    if (validation.Formula1?.Text.Contains("Preservation,") == true && !validation.Formula1.Text.Contains("Destruction"))
                        validation.Formula1.Text = "\"" + string.Join(",", Enum.GetNames(typeof(PathType))) + "\"";
                if (ConfigSheetNames.Matches(sheet.Name, "Enums"))
                {
                    var data = ws.GetFirstChild<SheetData>(); uint n = data.Elements<Row>().Max(r => r.RowIndex.Value) + 1;
                    var row = new Row { RowIndex = n };
                    string[] values = { "PathType", "Destruction", "毁灭" };
                    for (int i = 0; i < values.Length; i++) row.Append(new Cell { CellReference = ConfigWorkbook.Column(i + 1) + n, DataType = CellValues.InlineString, InlineString = new InlineString(new Text(values[i])) });
                    if (!data.Descendants<Cell>().Any(c => CellText(book, c) == "Destruction")) data.Append(row);
                }
                ws.Save();
            }
            doc.Save();
        }
        [MenuItem("Tools/MNBQ Characters/Verify Planned Roster")]
        public static void VerifyAndReport()
        {
            Directory.CreateDirectory(Root); var checks = new List<string>();
            void Check(bool pass, string text) { Require(pass, text); checks.Add(text); }
            var messages = new List<ImportMessage>(); var index = new ConfigAssetIndex("Assets/Config", messages); Errors(messages);
            var growths = new HashSet<CharacterGrowthConfig>(); var skills = new HashSet<SkillConfig>();
            foreach (var e in Entries)
            {
                Check(index.Units.TryGetValue(e.Id, out var u), e.Name + " identity exists");
                Check(u.displayName == e.Name && u.element == e.Element && u.path == e.Path, e.Name + " name element path");
                Check(u.prefab != null && AssetDatabase.GetAssetPath(u.prefab).EndsWith("/" + e.Resource + ".prefab"), e.Name + " weapon-matched prefab");
                Check(u.icon != null && !AssetDatabase.IsMainAsset(u.icon) && AssetDatabase.GetAssetPath(u.icon).EndsWith("/" + e.Resource + ".png"), e.Name + " child Sprite portrait");
                Check(u.growth != null && growths.Add(u.growth) && u.growth.ConfigId == "growth." + e.Id && u.growth.primaryStat == e.Primary, e.Name + " independent growth");
                Check(index.Items.items.Any(item => item != null && item.id == u.growth.shardItem), e.Name + " registered shard material");
                Check(u.skills.Count == 3 && u.skills.Select(s => s.kind).SequenceEqual(new[] { SkillKind.Basic, SkillKind.Skill, SkillKind.Ultimate }), e.Name + " three ordered skill slots");
                Check(u.skills.All(s => skills.Add(s) && s.IsAuthoringDraft && s.effectConfigs.Count == 0 && s.element == e.Element), e.Name + " independent empty skill drafts");
                Check(index.Catalog.Units.Count(x => x == u) == 1, e.Name + " unique catalog registration");
                var progress = new CharacterProgress { unitId = u.id, level = 80, ascension = 6 };
                var stats = CharacterStatCalculator.Calculate(u, progress, null, out _);
                Check(stats.health == Mathf.RoundToInt(e.Hp * 7.35f) && stats.attack == Mathf.RoundToInt(e.Atk * 7.35f) && stats.defence == Mathf.RoundToInt(e.Def * 7.35f) && stats.speed == e.Spd, e.Name + " actual level80 calculation");
                Check(Mathf.Approximately(stats.OffensiveStats.CritRate, .05f) && Mathf.Approximately(stats.OffensiveStats.CritDamage, .5f), e.Name + " fixed base critical attributes");
                var battle = new BattleCharacterSnapshot(u, progress, null).CreateUnit(0, 0);
                Check(battle.Level == 80 && battle.attack == stats.attack, e.Name + " battle snapshot reads computed growth");
            }
            var mainMessages = new List<ImportMessage>(); var main = ConfigImportService.Adapter.Parse(ConfigImportService.DefaultWorkbook, mainMessages); Errors(mainMessages);
            var subset = new ConfigTableData(); subset.Metadata["formatVersion"] = "3";
            var ids = new HashSet<string>(Entries.Select(e => e.Id));
            var gids = new HashSet<string>(Entries.Select(e => "growth." + e.Id));
            var materialIds = new HashSet<string>(Entries.Select(e => "shard_" + e.Id));
            var skillIds = new HashSet<int>(Entries.SelectMany(e => index.Units[e.Id].skills).Select(s => s.id));
            foreach (var schema in ConfigImportService.Adapter.Schemas) subset.MutableRows(schema.Name);
            foreach (var table in main.Tables)
                foreach (var row in table.Value)
                    if ((table.Key == "Units" || table.Key == "UnitSkills" || table.Key == "UnitTalents") && ids.Contains(row.Id)
                        || table.Key.StartsWith("Character", StringComparison.Ordinal) && gids.Contains(row.Id)
                        || table.Key == "SkillEffectGrowth" && gids.Contains(row.Id)
                        || table.Key == "Skills" && skillIds.Contains(row.Get<int>("skillId"))
                        || table.Key == "Materials" && materialIds.Contains(row.Id)) subset.Add(row);
            ConfigWorkbook.Write(Root + "/verify-subset.xlsx", subset, ConfigImportService.Adapter.Schemas);
            var again = ConfigImportService.Preview(Root + "/verify-subset.xlsx", "Assets/Config");
            Errors(again.Messages); Check(again.IsValid && again.Updates.Count == 0, "Repeated batch import makes zero changes and preserves bindings");
            foreach (var e in Entries) Check(main.Rows("Units").Count(r => r.Id == e.Id) == 1, e.Name + " authoritative workbook registration");
            Check(!index.Units.Values.Any(u => u.id.Contains("Kyudoko") || u.id.Contains("Bow Girl")), "Excluded archer not registered");
            var inventory = new InventoryService(index.Items, false); var roster = new CharacterRosterData();
            var profiles = new PlayerProfileCoordinator(new MemoryStore(), new PlayerProfileData { roster = roster, inventory = inventory.CreateSnapshot() }, inventory.Revision);
            var service = new CharacterProgressionService(index.Catalog, index.Items, inventory, roster, profiles);
            foreach (var e in Entries)
            {
                var preview = service.Preview(new CharacterRequest { operation = CharacterOperation.Acquire, unitId = e.Id });
                Check(preview.Success, e.Name + " acquire preview: " + preview.Message);
                Check(service.TryCommit(preview, out string reason), e.Name + " acquire commit: " + reason);
                Check(service.OwnedCharacters.Any(u => u.id == e.Id) && service.GetCharacter(e.Id).level == 1, e.Name + " owned character service visibility");
                Check(service.Stats(e.Id).health == Mathf.RoundToInt(e.Hp), e.Name + " service reads initial base stats");
            }
            var mainPreview = ConfigImportService.Preview(ConfigImportService.DefaultWorkbook, "Assets/Config");
            File.WriteAllText(Root + "/seraino-diagnostic.txt", "skills SO=" + string.Join(",", index.Units["Seraino"].skills.Select(s => s.id)) + "\nExcel=" + string.Join(",", main.Rows("UnitSkills").Where(r => r.Id == "Seraino").Select(r => r.Get<int>("skillId") + ":" + r.Get<UnitSkillRole>("role") + ":" + r.Get<int>("order"))) + "\nTalents=" + main.Rows("UnitTalents").Count(r => r.Id == "Seraino"));
            File.WriteAllText(Root + "/full-workbook-preview.txt", string.Join("\n\n", mainPreview.Messages));
            Check(mainPreview.IsValid, "Authoritative workbook fully validates; existing user edits are only previewed");
            Check(!mainPreview.Messages.Any(m => m.Kind == ImportMessageKind.Modified && m.Id == "Seraino"),
                "Full workbook will not overwrite completed Seraino settings");
            var regression = new Dictionary<string, string>();
            void Run(string key, Action action) { try { action(); regression[key] = "passed"; } catch (Exception ex) { regression[key] = ex.ToString(); } }
            Run("SharedGrowth", CharacterSharedGrowthVerification.Run);
            Run("CharacterProgression.SixCharacterFixture", () => typeof(BattleContentAuthoringVerification).GetMethod("ProgressionFixture", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null));
            foreach (string method in new[] { "ServiceChecks", "ResourceChecks", "EnemyDecisionChecks", "ResolutionChecks", "WaveChecks", "PersistenceChecks" })
                Run("Battle." + method, () => typeof(BattleActionVerification).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null));
            var report = new { finished = DateTimeOffset.Now, checkCount = checks.Count, checks, regression,
                characters = Entries.Select(e => new { e.Id, e.Name, element = e.Element.ToString(), path = e.Path.ToString(), resource = e.Resource,
                    unit = AssetDatabase.GetAssetPath(index.Units[e.Id]), growth = AssetDatabase.GetAssetPath(index.Units[e.Id].growth), skillIds = index.Units[e.Id].skills.Select(s => s.id) }) };
            string json = Newtonsoft.Json.JsonConvert.SerializeObject(report, Newtonsoft.Json.Formatting.Indented);
            File.WriteAllText(Root + "/verification.json", json);
            Directory.CreateDirectory("Docs/Verification/MnbqRoster"); File.WriteAllText("Docs/Verification/MnbqRoster/Results.json", json);
            Debug.Log("Planned roster verified: " + checks.Count + " checks; see Docs/Verification/MnbqRoster/Results.json");
        }
    }
}
