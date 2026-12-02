using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Battle.Editor.ConfigImport;
using Game.Characters;
using Game.Inventory;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.EditorTools
{
    /// <summary>Explicit migration mailbox; never changes project assets on script reload.</summary>
    [InitializeOnLoad]
    internal static class ChineseConstellationMigration
    {
        private const string Root = "Temp/ChineseConstellation";
        static ChineseConstellationMigration() => EditorApplication.update += Poll;
        private static void Poll()
        {
            string path = Root + "/request.txt";
            if (!File.Exists(path) || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            string command = File.ReadAllText(path).Trim(); File.Delete(path);
            try { if (command == "apply") Apply(); else if (command == "verify") Verify(); else throw new InvalidOperationException(command); }
            catch (Exception e) { File.WriteAllText(Root + "/error.txt", e.ToString()); Debug.LogException(e); }
        }
        private static void Require(bool value, string name) { if (!value) throw new InvalidOperationException(name); }
        private static void Errors(IEnumerable<ImportMessage> messages)
            => Require(!messages.Any(m => m.Kind == ImportMessageKind.Error), string.Join("\n", messages.Where(m => m.Kind == ImportMessageKind.Error)));
        private static string Candidate => Root + "/candidate.xlsx";
        private static ConfigTableData Read(string path, List<ImportMessage> messages) => ConfigImportService.Adapter.Parse(path, messages);
        internal static void Apply()
        {
            ConfigImportService.EnsureEditorReady();
            string source = ConfigImportService.DefaultWorkbook;
            byte[] original = ConfigImportService.ReadWorkbookSnapshot(source);
            Require(ConfigImportService.Hash(original) == File.ReadAllText(Root + "/source-hash.txt").Trim(), "Source workbook changed. Rebuild candidate.");
            var messages = new List<ImportMessage>(); var index = new ConfigAssetIndex("Assets/Config", messages); Errors(messages);
            var data = Read(Candidate, messages); Errors(messages);
            // Apply only the two requested data families. Leave all other pending workbook edits untouched.
            var subset = new ConfigTableData(); subset.Metadata["formatVersion"] = "3";
            foreach (var schema in ConfigImportService.Adapter.Schemas) subset.MutableRows(schema.Name);
            foreach (string table in new[] { "CharacterGrowth", "CharacterGrowthStages", "CharacterRanks", "SkillEffectGrowth" })
                foreach (var row in data.Rows(table)) subset.Add(ConfigRow.Create(table, row.Values));
            var itemIds = new HashSet<string>(data.Rows("CharacterGrowth").Select(r => r.Get<string>("shardItem")));
            foreach (var row in data.Rows("Materials").Where(r => itemIds.Contains(r.Id))) subset.Add(ConfigRow.Create("Materials", row.Values));
            string batch = Root + "/migration-batch.xlsx";
            if (File.Exists(batch)) File.Delete(batch);
            ConfigWorkbook.Write(batch, subset, ConfigImportService.Adapter.Schemas);
            var plan = ConfigImportService.Preview(batch, "Assets/Config"); Errors(plan.Messages);
            string backup = "ConfigImportBackups/ChineseConstellation-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"); Directory.CreateDirectory(backup);
            File.WriteAllBytes(backup + "/Workbook.xlsx", original);
            // Capture full configuration hashes for post-migration preservation checks.
            var baseline = AssetDatabase.GetAllAssetPaths().Where(p => p.StartsWith("Assets/Config/") && (p.EndsWith(".asset") || p.EndsWith(".meta"))).Where(File.Exists)
                .ToDictionary(p => p, ConfigImportService.FileHash);
            File.WriteAllText(Root + "/asset-baseline.json", Newtonsoft.Json.JsonConvert.SerializeObject(baseline));
            File.WriteAllText(Root + "/plan.txt", string.Join("\n\n", plan.Messages));
            using (var probe = new FileStream(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            string assetBackup = ConfigImportService.Apply(plan);
            try { ConfigWorkbookFiles.Publish(Candidate, source, ConfigImportService.Hash(original)); }
            catch { if (plan.Updates.Count > 0) ConfigImportService.Restore(assetBackup); throw; }
            File.WriteAllText(Root + "/applied.json", Newtonsoft.Json.JsonConvert.SerializeObject(new { backup, assetBackup, updates = plan.Updates.Count, finished = DateTimeOffset.Now }, Newtonsoft.Json.Formatting.Indented));
            Verify();
        }
        private sealed class MemoryStore : IPlayerProfileStore
        {
            internal bool Fail; internal PlayerProfileData Saved;
            public bool TrySave(PlayerProfileData profile, out string reason)
            { reason = Fail ? "simulated save failure" : null; if (!Fail) Saved = profile.Copy(); return !Fail; }
        }
        internal static void Verify()
        {
            var checks = new List<string>();
            void Check(bool value, string name) { Require(value, name); checks.Add(name); }
            var messages = new List<ImportMessage>(); var index = new ConfigAssetIndex("Assets/Config", messages); Errors(messages);
            foreach (var g in index.Growths.Values)
                Check(g.duplicateShards == 1 && g.shardCosts.All(c => c == 1), "one constellation reward and costs: " + g.ConfigId);
            var data = Read(ConfigImportService.DefaultWorkbook, messages); Errors(messages);
            ConfigImportService.Adapter.Validate(data, index, messages); Errors(messages);
            Check(true, "Chinese authoritative workbook parses and validates");
            string roundtrip = Root + "/export-roundtrip-" + Guid.NewGuid().ToString("N") + ".xlsx";
            Errors(ConfigImportService.Export(roundtrip, "Assets/Config", false));
            var exportedPlan = ConfigImportService.Preview(roundtrip, "Assets/Config"); Errors(exportedPlan.Messages);
            Check(exportedPlan.IsValid && exportedPlan.Updates.Count == 0, "Chinese export reimport has zero asset changes");
            Errors(ConfigWorkbookReferences.Refresh(roundtrip, "Assets/Config"));
            Check(ConfigImportService.Preview(roundtrip, "Assets/Config").IsValid, "Chinese reference helper refresh preserves valid workbook");
            var migrationData = Read(Root + "/migration-batch.xlsx", new List<ImportMessage>());
            var repeatMessages = new List<ImportMessage>(); ConfigImportService.Adapter.Validate(migrationData, index, repeatMessages); Errors(repeatMessages);
            Check(ConfigImportService.Adapter.BuildUpdates(migrationData, index, repeatMessages).Count == 0, "Repeated constellation import is unchanged");
            var unitSource = index.Units.Values.First(u => u.growth != null && index.Kinds[u.id] == UnitTableKind.Ally);
            var unit = Object.Instantiate(unitSource); var growth = Object.Instantiate(unit.growth); unit.growth = growth;
            var catalog = ScriptableObject.CreateInstance<UnitCatalog>(); catalog.Register(unit);
            var store = new MemoryStore(); var inventory = new InventoryService(index.Items, false); var roster = new CharacterRosterData();
            var profile = new PlayerProfileData { roster = roster, inventory = inventory.CreateSnapshot() };
            var coordinator = new PlayerProfileCoordinator(store, profile, inventory.Revision);
            var service = new CharacterProgressionService(catalog, index.Items, inventory, roster, coordinator);
            try
            {
                bool Commit(CharacterOperation op)
                { var p = service.Preview(new CharacterRequest { unitId = unit.id, operation = op }); return p.Success && service.TryCommit(p, out _); }
                Check(Commit(CharacterOperation.Acquire), "first acquisition grants character");
                Check(inventory.GetQuantity(growth.shardItem) == 0, "first acquisition does not grant constellation");
                string before = JsonUtility.ToJson(service.CreateSnapshot()), itemsBefore = JsonUtility.ToJson(inventory.CreateSnapshot());
                var preview = service.Preview(new CharacterRequest { unitId = unit.id, operation = CharacterOperation.Acquire });
                Check(preview.Success && before == JsonUtility.ToJson(service.CreateSnapshot()) && itemsBefore == JsonUtility.ToJson(inventory.CreateSnapshot()), "duplicate preview is pure");
                store.Fail = true; Check(!service.TryCommit(preview, out _) && inventory.GetQuantity(growth.shardItem) == 0, "failed save grants no constellation"); store.Fail = false;
                growth.duplicateShards = 999; growth.shardCosts = new[] { 99, 99, 99, 99, 99 };
                Check(Commit(CharacterOperation.Acquire) && inventory.GetQuantity(growth.shardItem) == 1, "duplicate acquisition grants exactly one despite legacy numbers");
                for (int rank = 1; rank <= 5; rank++)
                {
                    if (rank > 1) Check(Commit(CharacterOperation.Acquire), "duplicate supplies next constellation " + rank);
                    var p = service.Preview(new CharacterRequest { unitId = unit.id, operation = CharacterOperation.Rank });
                    Check(p.Success && p.Costs.Count == 1 && p.Costs[0].quantity == 1, "rank preview costs one " + rank);
                    Check(service.TryCommit(p, out _) && service.GetCharacter(unit.id).rank == rank && inventory.GetQuantity(growth.shardItem) == 0, "rank commit consumes exactly one " + rank);
                }
                Check(!service.Preview(new CharacterRequest { unitId = unit.id, operation = CharacterOperation.Rank }).Success, "existing rank cap preserved");
                var diskInventory = new InventoryService(index.Items, false); Check(diskInventory.TryRestore(store.Saved.inventory, out _, false), "saved inventory restores");
                var reload = new CharacterProgressionService(catalog, index.Items, diskInventory, store.Saved.roster, new PlayerProfileCoordinator(store, store.Saved, diskInventory.Revision));
                Check(reload.GetCharacter(unit.id).rank == 5, "saved rank survives reload");
                var old = data.Rows("CharacterRanks").First(); old.Values["shardCost"] = 2;
                var invalid = new List<ImportMessage>(); ConfigImportService.Adapter.Validate(data, index, invalid);
                Check(invalid.Any(m => m.Kind == ImportMessageKind.Error && m.Column == "shardCost"), "non-one rank cost rejected by import"); old.Values["shardCost"] = 1;
            }
            finally { Object.DestroyImmediate(unit); Object.DestroyImmediate(growth); Object.DestroyImmediate(catalog); }
            var regressions = new Dictionary<string, string>();
            void Run(string name, Action action) { try { action(); regressions[name] = "passed"; } catch (Exception e) { regressions[name] = e.ToString(); } }
            Run("SharedGrowth", CharacterSharedGrowthVerification.Run);
            foreach (string method in new[] { "ServiceChecks", "ResolutionChecks", "WaveChecks", "PersistenceChecks" })
                Run("Battle." + method, () => typeof(BattleActionVerification).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null));
            File.WriteAllText(Root + "/verification.json", Newtonsoft.Json.JsonConvert.SerializeObject(new { finished = DateTimeOffset.Now, count = checks.Count, checks, regressions }, Newtonsoft.Json.Formatting.Indented));
            Directory.CreateDirectory("Docs/Verification/ChineseConstellation"); File.Copy(Root + "/verification.json", "Docs/Verification/ChineseConstellation/Results.json", true);
            Debug.Log("Chinese workbook and constellation checks passed: " + checks.Count);
        }
    }
}
