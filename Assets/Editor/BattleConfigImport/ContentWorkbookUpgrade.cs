using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Battle.Editor.ConfigImport
{
    internal static class ContentWorkbookUpgrade
    {
        internal static IReadOnlyList<ImportMessage> Upgrade(string source, string destination, string scope)
        {
            if (Path.GetFullPath(source).Equals(Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("升级必须另存，不能覆盖旧表和未导入编辑。");
            var messages = new List<ImportMessage>();
            var index = new ConfigAssetIndex(scope, messages);
            var old = ConfigImportService.Adapter.Parse(source, messages);
            if (messages.Any(m => m.Kind == ImportMessageKind.Error)) return messages;
            if (old.Metadata.GetValueOrDefault("formatVersion") == "3") throw new InvalidOperationException("已经是新版，无需升级。");
            var current = ConfigImportService.Adapter.Export(index, messages);
            var next = new ConfigTableData();
            foreach (var p in old.Metadata) next.Metadata[p.Key] = p.Value;
            next.Metadata["formatVersion"] = "3";
            next.Metadata["upgradedFrom"] = Path.GetFileName(source);
            foreach (var schema in ContentConfigTableAdapter.ContentSchemas)
            {
                next.MutableRows(schema.Name);
                // New tables come from current assets. Existing data retains the user's pending rows.
                var rows = old.Tables.ContainsKey(schema.Name) ? old.Rows(schema.Name) : current.Rows(schema.Name);
                foreach (var row in rows)
                {
                    var r = new ConfigRow { Sheet = schema.Name, Number = row.Number };
                    foreach (var c in schema.Columns)
                    {
                        if (row.Values.TryGetValue(c.Name, out var value)) r.Values[c.Name] = value;
                        else if (schema.Name == "Skills" && c.Name == "description")
                            r.Values[c.Name] = index.Skills.TryGetValue(row.Get<int>("skillId"), out var s) ? s.DesignDescription ?? "" : "";
                        else if (c.OptionalColumn) continue;
                        else throw new InvalidOperationException(schema.Name + "/" + row.Id + " 缺少字段 " + c.Name);
                    }
                    next.Add(r);
                }
            }
            BattleTableSchema.CompleteLegacyUnitColumns(next, index);
            // Old custom enum names are only documentation; they never defined executable rules.
            messages.Add(new(ImportMessageKind.Warning, "Upgrade", 0, "", "", "新版不再导入旧SkillEffects/Buffs行为列和角色枚举天赋参数；Unity现有行为保持。请检查新天赋登记和描述。"));
            string expected = ConfigWorkbookFiles.CurrentHash(destination);
            Directory.CreateDirectory("Temp/BattleConfigImport");
            string temp = "Temp/BattleConfigImport/upgrade-" + Guid.NewGuid().ToString("N") + ".xlsx";
            try
            {
                ConfigWorkbook.Write(temp, next, ContentConfigTableAdapter.ContentSchemas);
                ConfigWorkbookReferences.Enrich(temp, next, index);
                ConfigWorkbookFiles.Publish(temp, destination, expected);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            return messages;
        }
    }
}
