using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Battle/SkillConfig")]
public class SkillConfig : ScriptableObject
{
    public int id;
    public string  Name;
    [SerializeField, TextArea(3, 8)] private string designDescription;
    [SerializeField] private bool authoringDraft;
    public string DesignDescription => designDescription;
    public bool IsAuthoringDraft => authoringDraft;
    public void SetAuthoringInfo(string description, bool draft)
    { designDescription = description; authoringDraft = draft; }
    [SerializeField] private List<string> tags = new();
    public IReadOnlyList<string> Tags => tags;
    public void SetTags(IEnumerable<string> values) => tags = values == null ? new() : new List<string>(values);
    public SkillKind kind;
    public ElementType element;
    public int skillPointCost;
    public int skillPointGain;
    public int energyCost;
    public int energyGain;
    public TargetRule targetRule;
    public TargetSide targetSide;       //目标是我方还是敌方
    public List<EffectConfig> effectConfigs;    //技能效果
}
