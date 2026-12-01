using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Battle.Logic;
using Game.Characters;
using UnityEditor;
using UnityEngine;

/// <summary>Explicit one-time conversion. Existing IDs, effects and authored presentation stay intact.</summary>
public static class BattleTalentMigration
{
    [MenuItem("Tools/Battle/迁移旧天赋为独立资产")]
    public static void Run()
    {
        string backup = "ConfigImportBackups/TalentMigration-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        var migrated = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:UnitConfig", new[] { "Assets/Config" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid); var u = AssetDatabase.LoadAssetAtPath<UnitConfig>(path);
            if (u == null || u.UsesTalentAssets || u.growth == null || u.growth.talent == CharacterTalent.None) continue;
            if (EditorUtility.IsDirty(u)) throw new InvalidOperationException("角色有未保存编辑，迁移已停止：" + path);
            Directory.CreateDirectory(backup + "/" + Path.GetDirectoryName(path));
            File.Copy(path, backup + "/" + path); File.Copy(path + ".meta", backup + "/" + path + ".meta");
            string folder = Path.GetDirectoryName(path).Replace('\\', '/').Split(new[] { "/Units/" }, StringSplitOptions.None)[0] + "/Talents";
            EnsureFolder(folder);
            string talentPath = folder + "/Talent_" + u.id + ".asset";
            var talent = AssetDatabase.LoadAssetAtPath<BattleTalentConfig>(talentPath);
            if (talent == null)
            {
                talent = ScriptableObject.CreateInstance<BattleTalentConfig>();
                talent.InitializeIdentity("talent." + u.id, u.displayName + "天赋", "从旧配置迁移；具体规则在Unity维护。");
                AssetDatabase.CreateAsset(talent, talentPath);
                Configure(talent, u);
                talent.AuthoringComplete = true; EditorUtility.SetDirty(talent); AssetDatabase.SaveAssetIfDirty(talent);
            }
            u.SetTalentBindings(new List<BattleTalentBinding> { new(talent, u.growth.talentUnlockLevel) });
            EditorUtility.SetDirty(u); AssetDatabase.SaveAssetIfDirty(u);
            migrated.Add(path + " -> " + talentPath);
        }
        if (migrated.Count > 0)
        { Directory.CreateDirectory(backup); File.WriteAllText(backup + "/migration.txt", string.Join("\n", migrated)); }
        Debug.Log("天赋迁移完成：" + migrated.Count + "。原角色文件备份：" + backup);
    }
    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/')); AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\', '/'), Path.GetFileName(path));
    }
    internal static void Configure(BattleTalentConfig talent, UnitConfig owner)
    {
        var g = owner.growth; var so = new SerializedObject(talent);
        var rules = so.FindProperty("rules"); rules.arraySize = 1;
        var r = rules.GetArrayElementAtIndex(0);
        Set(r, "key", "legacy"); Set(r, "trigger", (int)TalentTrigger.ActionEnd); Set(r, "relation", (int)TalentRelation.Self);
        Set(r, "chance", 1f); Set(r, "maxTriggers", 1); Set(r, "deduplicate", (int)TalentPeriod.Action);
        var ops = r.FindPropertyRelative("operations"); ops.arraySize = 1;
        var op = ops.GetArrayElementAtIndex(0); Set(op, "kind", (int)TalentOperationKind.Effect);
        Set(op, "target", (int)TalentTarget.Owner);
        void Effect(SerializedProperty p, EffectType type, float value, StatType stat = StatType.Attack)
        { Set(p, "effect.effectType", (int)type); Set(p, "effect.value", value); Set(p, "effect.scaleStat", (int)stat); Set(p, "effect.origin", (int)EffectOrigin.Talent); Set(p, "effect.stack", 1); Set(p, "effect.buffValueMultiplier", 1f); }
        void Condition(int n, TalentConditionKind kind)
        {
            var any = r.FindPropertyRelative("any"); any.arraySize = 1;
            var all = any.GetArrayElementAtIndex(0).FindPropertyRelative("all"); if (all.arraySize <= n) all.arraySize = n + 1;
            Set(all.GetArrayElementAtIndex(n), "kind", (int)kind);
            Set(all.GetArrayElementAtIndex(n), "negate", false);
        }
        SerializedProperty C(int n) => r.FindPropertyRelative("any").GetArrayElementAtIndex(0).FindPropertyRelative("all").GetArrayElementAtIndex(n);
        switch (g.talent)
        {
            case CharacterTalent.Aegis:
                Set(r, "trigger", (int)TalentTrigger.TurnStart); Set(r, "deduplicate", (int)TalentPeriod.None);
                Set(op, "target", (int)TalentTarget.Allies); Set(op, "sort", (int)TalentSort.LowestHealth); Set(op, "targetLimit", 1);
                Effect(op, EffectType.AddShield, g.talentValue, StatType.Defence); break;
            case CharacterTalent.Verdant:
                Set(op, "target", (int)TalentTarget.Affected); Condition(0, TalentConditionKind.AffectedAlly);
                string path = AssetDatabase.GetAssetPath(talent).Replace(".asset", "_Buff.asset");
                var buff = AssetDatabase.LoadAssetAtPath<BuffConfig>(path);
                if (buff == null)
                {
                    buff = ScriptableObject.CreateInstance<BuffConfig>(); buff.id = 960001; buff.Name = "春风庇护";
                    buff.stat = StatType.Defence; buff.value = g.talentValue; buff.durationTimes = g.talentDuration; buff.maxStack = 1;
                    AssetDatabase.CreateAsset(buff, path);
                }
                Effect(op, EffectType.ApplyBuff, 0); Set(op, "effect.buff", buff); Set(op, "effect.buffId", buff.id);
                Condition(0, TalentConditionKind.Number); Set(C(0), "number.source", (int)TalentValueSource.HealedCount); Set(C(0), "number.multiplier", 1f); Set(C(0), "value", 1f);
                Set(op, "target", (int)TalentTarget.Healed); break;
            case CharacterTalent.VoltHunt:
                Condition(0, TalentConditionKind.Killed); Effect(op, EffectType.GainEnergy, g.talentEnergy);
                ops.arraySize = 2; var advance = ops.GetArrayElementAtIndex(1); Set(advance, "target", (int)TalentTarget.Owner); Effect(advance, EffectType.AdvanceAction, g.talentSecondary);
                Set(advance, "effect.deferSelfAdvance", false); break;
            case CharacterTalent.FrostNova:
                Condition(0, TalentConditionKind.Number); Set(C(0), "number.source", (int)TalentValueSource.AffectedCount); Set(C(0), "number.multiplier", 1f); Set(C(0), "value", 2f);
                Condition(1, TalentConditionKind.ActionOrigin); Set(C(1), "origin", (int)BattleActionOrigin.FollowUp); Set(C(1), "negate", true);
                Condition(2, TalentConditionKind.ActionOrigin); Set(C(2), "origin", (int)BattleActionOrigin.Counter); Set(C(2), "negate", true);
                var skill = owner.talentAction;
                if (skill == null)
                {
                    string skillPath = AssetDatabase.GetAssetPath(talent).Replace(".asset", "_FollowUp.asset");
                    skill = AssetDatabase.LoadAssetAtPath<SkillConfig>(skillPath);
                    if (skill == null)
                    {
                        skill = ScriptableObject.CreateInstance<SkillConfig>(); skill.id = 970001; skill.Name = "寒星追加攻击";
                        skill.kind = SkillKind.Skill; skill.element = owner.element; skill.targetSide = TargetSide.OtherSide; skill.targetRule = TargetRule.AoE;
                        skill.effectConfigs = new() { new() { key = "Talent.FrostNova.FollowUp", origin = EffectOrigin.Talent, effectType = EffectType.Damage, value = g.talentValue, scaleStat = StatType.Attack } };
                        AssetDatabase.CreateAsset(skill, skillPath);
                    }
                    owner.talentAction = skill;
                }
                Set(op, "kind", (int)TalentOperationKind.FollowUp); Set(op, "target", (int)TalentTarget.Affected); Set(op, "skill", skill);
                Set(op, "fallback", (int)BattleTargetFallback.Cancel); Set(op, "priority", 100); break;
            case CharacterTalent.UmbralHex:
                Condition(0, TalentConditionKind.AppliedDebuff); Effect(op, EffectType.GainEnergy, g.talentEnergy); break;
            case CharacterTalent.AstralChord:
                Condition(0, TalentConditionKind.SkillKind); Set(C(0), "skillKind", (int)SkillKind.Basic); Set(C(0), "negate", true);
                Condition(1, TalentConditionKind.AffectedAlly); Set(op, "target", (int)TalentTarget.OtherAllies); Effect(op, EffectType.GainEnergy, g.talentEnergy); break;
            default: throw new InvalidOperationException("未支持迁移的旧天赋：" + g.talent);
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }
    internal static void Set(SerializedProperty root, string path, object value)
    {
        var p = root.FindPropertyRelative(path) ?? throw new InvalidOperationException(path);
        if (value is string text) p.stringValue = text;
        else if (value is bool flag) p.boolValue = flag;
        else if (value is float number) p.floatValue = number;
        else if (value is int integer) p.intValue = integer;
        else p.objectReferenceValue = (UnityEngine.Object)value;
    }
}
