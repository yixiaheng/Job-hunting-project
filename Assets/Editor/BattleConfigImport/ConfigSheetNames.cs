using System;
using System.Collections.Generic;
using System.Linq;

namespace Battle.Editor.ConfigImport
{
    // Internal table keys stay stable; workbook titles use Chinese. English workbooks remain readable.
    internal static class ConfigSheetNames
    {
        internal static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Instructions"] = "填写说明", ["Units"] = "角色配置", ["Skills"] = "技能登记",
            ["UnitSkills"] = "角色技能关联", ["Materials"] = "材料配置", ["Talents"] = "天赋登记",
            ["UnitTalents"] = "角色天赋关联", ["GrowthStages"] = "全局等级成长", ["CharacterGrowth"] = "角色成长配置",
            ["CharacterGrowthStages"] = "角色突破配置", ["CharacterRanks"] = "角色命之座升阶", ["SkillEffectGrowth"] = "技能效果成长",
            ["SkillEffects"] = "技能效果配置", ["Buffs"] = "状态配置", ["Enums"] = "枚举说明", ["Meta"] = "工作簿信息",
            ["RefUnits"] = "查询角色", ["RefSkills"] = "查询技能", ["RefBuffs"] = "查询状态",
            ["RefCharacterGrowth"] = "查询角色成长", ["RefMaterials"] = "查询材料", ["RefTalents"] = "查询天赋", ["RefSkillEffects"] = "查询技能效果"
        };
        internal static string Display(string key) => Names.TryGetValue(key, out var title) ? title : key;
        internal static string Key(string title) => Names.FirstOrDefault(p => p.Value == title).Key ?? title;
        internal static bool Matches(string title, string key) => Key(title) == key;
    }
}
