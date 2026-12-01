using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Battle.Logic;
using UnityEditor;
using UnityEngine;

public static class BattleContentChecks
{
    public static IEnumerable<string> Talent(BattleTalentConfig talent)
    {
        if (talent == null) { yield return "天赋引用为空"; yield break; }
        var states = new HashSet<string>();
        foreach (var s in talent.States)
        {
            if (s == null || string.IsNullOrWhiteSpace(s.Key) || !states.Add(s.Key)) yield return "状态key为空或重复";
            else if (s.Initial > s.Capacity || s.Capacity < 1) yield return "状态容量/初始值不合法：" + s.Key;
        }
        var rules = new HashSet<string>();
        foreach (var r in talent.Rules)
        {
            if (r == null) { yield return "规则为空"; continue; }
            if (string.IsNullOrWhiteSpace(r.Key) || !rules.Add(r.Key)) yield return "规则key为空或重复";
            if (r.Operations.Count == 0) yield return r.Key + " 没有操作";
            int queued = r.Operations.Count(o => o.Kind == TalentOperationKind.FollowUp || o.Kind == TalentOperationKind.Counter);
            if (queued > 1) yield return r.Key + " 每条规则最多预约一个独立行动；需要多个行动时拆成规则";
            foreach (var c in r.Any.SelectMany(g => g.All))
            {
                if (c.Number.Source == TalentValueSource.State && !states.Contains(c.Number.State ?? "")) yield return r.Key + " 条件引用未知计数";
                if (c.Kind == TalentConditionKind.HasBuff && c.Buff == null) yield return r.Key + " 条件缺少Buff";
                if (c.Kind == TalentConditionKind.SkillId && c.Skill == null) yield return r.Key + " 条件缺少技能";
            }
            foreach (var op in r.Operations)
            {
                if (op.Kind == TalentOperationKind.FollowUp || op.Kind == TalentOperationKind.Counter)
                { if (op.Skill == null || op.Skill.IsAuthoringDraft || op.Skill.effectConfigs == null || op.Skill.effectConfigs.Count == 0) yield return r.Key + " 追击/反击技能未完成"; }
                else if (op.Kind != TalentOperationKind.Effect && !states.Contains(op.State ?? "")) yield return r.Key + " 操作引用未知计数";
                if (op.Number.Source == TalentValueSource.State && !states.Contains(op.Number.State ?? "")) yield return r.Key + " 数值引用未知计数";
                if (op.Kind == TalentOperationKind.Effect && op.Effect.effectType == EffectType.ApplyBuff && op.Effect.buff == null) yield return r.Key + " 缺少Buff引用";
            }
        }
    }
    public static IEnumerable<string> Unit(UnitConfig u)
    {
        if (u.prefab == null) yield return "模型prefab未绑定";
        if (u.icon == null) yield return "头像未绑定";
        if (u.growth == null) yield return "成长未绑定（敌人可忽略）";
        if (u.skills == null || u.skills.Count == 0) yield return "没有主动技能";
        foreach (var s in u.skills ?? new())
        {
            if (s == null) { yield return "技能引用为空"; continue; }
            if (s.IsAuthoringDraft || s.effectConfigs == null || s.effectConfigs.Count == 0) yield return s.Name + " 尚未完成规则配置";
            var actor = u.prefab != null ? u.prefab.GetComponent<Battle.Presentation.BattleActorPresentation>() : null;
            if (actor == null || actor.Resolve(s.id) == null) yield return s.Name + " 未设置角色prefab专属演出（如用场景公共映射需实战核对）";
        }
        foreach (var t in u.Talents)
        {
            if (t?.Talent == null) { yield return "天赋引用为空"; continue; }
            if (t.Talent.IsDraft) yield return t.Talent.DisplayName + " 天赋尚未完成";
            foreach (var error in Talent(t.Talent)) yield return t.Talent.DisplayName + ": " + error;
        }
    }
    [MenuItem("Tools/Battle/检查选中角色配置")]
    public static void Selected()
    {
        if (Selection.activeObject is not UnitConfig u) { Debug.LogWarning("请先选中UnitConfig"); return; }
        var issues = Unit(u).ToArray();
        Debug.Log(issues.Length == 0 ? "角色配置检查通过：" + u.displayName : u.displayName + " 待完善：\n" + string.Join("\n", issues));
    }
}

[CustomEditor(typeof(SkillConfig))]
public sealed class BattleSkillConfigEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.HelpBox("Excel管理ID、名称、类型、设计描述。以下目标、消耗、效果由Unity维护，重导入保留。", MessageType.Info);
        DrawPropertiesExcluding(serializedObject, "m_Script");
        serializedObject.ApplyModifiedProperties();
        var skill = (SkillConfig)target;
        if (GUILayout.Button("补齐效果稳定key（已有key不变）"))
        {
            Undo.RecordObject(skill, "Assign effect keys");
            var keys = new HashSet<string>((skill.effectConfigs ?? new()).Where(e => e != null && !string.IsNullOrWhiteSpace(e.key)).Select(e => e.key));
            for (int i = 0; i < (skill.effectConfigs?.Count ?? 0); i++)
            {
                var e = skill.effectConfigs[i]; if (e == null || !string.IsNullOrWhiteSpace(e.key)) continue;
                string key = "skill." + skill.id + ".effect." + i; while (!keys.Add(key)) key += "_"; e.key = key;
            }
            EditorUtility.SetDirty(skill);
        }
        foreach (var e in skill.effectConfigs ?? new()) if (e != null && !string.IsNullOrWhiteSpace(e.key))
            if (GUILayout.Button("复制效果key：" + e.key)) EditorGUIUtility.systemCopyBuffer = e.key;
        if (skill.IsAuthoringDraft) EditorGUILayout.HelpBox("草稿技能不能执行。配置效果后取消Authoring Draft。", MessageType.Warning);
    }
}

[CustomEditor(typeof(BattleTalentConfig))]
public sealed class BattleTalentConfigEditor : Editor
{
    public override void OnInspectorGUI()
    {
        EditorGUILayout.HelpBox("Excel登记名称与描述；States为本场计数，Rules为具体规则。Any组间任一，All组内全部。Constant数值=Multiplier+Offset。完成后勾选Authoring Complete。", MessageType.Info);
        DrawDefaultInspector();
        var talent = (BattleTalentConfig)target;
        foreach (string issue in BattleContentChecks.Talent(talent)) EditorGUILayout.HelpBox(issue, MessageType.Error);
        if (talent.IsDraft) EditorGUILayout.HelpBox("尚未完成：本天赋不会运行，其他已完成天赋不受影响。", MessageType.Warning);
    }
}

/// <summary>Explicit local verification mailbox. No startup migrations or asset writes.</summary>
[InitializeOnLoad]
internal static class BattleContentVerificationMailbox
{
    static BattleContentVerificationMailbox() => EditorApplication.update += Update;
    private static void Update()
    {
        const string request = "Temp/ContentAuthoring.request";
        if (!File.Exists(request) || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlaying) return;
        string command = File.ReadAllText(request).Trim(); File.Delete(request);
        try
        {
            if (command == "refresh") { AssetDatabase.Refresh(); return; }
            if (command == "migrate") { BattleTalentMigration.Run(); return; }
            if (command == "regress") { BattleContentAuthoringVerification.Regress(); return; }
            if (command == "workbooks") { BattleContentAuthoringVerification.Workbooks(); return; }
            if (command != "verify") throw new InvalidOperationException("未知验证请求");
            BattleContentAuthoringVerification.Run();
        }
        catch (Exception e) { File.WriteAllText("Temp/ContentAuthoring.error.txt", e.ToString()); Debug.LogException(e); }
    }
}
