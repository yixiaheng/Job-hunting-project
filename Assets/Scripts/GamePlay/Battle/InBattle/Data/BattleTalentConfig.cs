using System;
using System.Collections.Generic;
using UnityEngine;

namespace Battle.Logic
{
    public enum TalentTrigger { BattleStart, WaveStart, TurnStart, TurnEnd, ActionEnd, AttackEnd, Damage, Heal, BuffAdded, BuffRefreshed, BuffRemoved, BuffExpired, Kill, StateChanged }
    public enum TalentRelation { Self, Ally, Enemy, Any }
    public enum TalentPeriod { None, Attack, Action, OwnerTurn, Wave, Battle }
    public enum TalentTarget { Owner, EventSource, EventTarget, MainTarget, Affected, Allies, Enemies, AdjacentEnemies, Healed, OtherAllies }
    public enum TalentSort { Slot, LowestHealth, HighestHealth }
    public enum TalentValueSource { Constant, OwnerStat, TargetStat, OwnerHealthRatio, TargetHealthRatio, OwnerMissingHealth, EventAmount, State, AffectedCount, HealedCount, EventSourceStat }
    public enum TalentCompare { GreaterOrEqual, LessOrEqual, Equal, Greater, Less, NotEqual }
    public enum TalentConditionKind { Number, HasBuff, SkillKind, ActionOrigin, SkillId, SkillTag, TargetAlive, AppliedDebuff, AffectedAlly, Killed }
    public enum TalentOperationKind { Effect, SetState, AddState, ConsumeState, FollowUp, Counter }

    [Serializable]
    public sealed class BattleTalentBinding
    {
        [SerializeField] private BattleTalentConfig talent;
        [SerializeField, Min(1)] private int unlockLevel = 1;
        public BattleTalentConfig Talent => talent;
        public int UnlockLevel => unlockLevel;
        public BattleTalentBinding(BattleTalentConfig talent, int unlockLevel = 1) { this.talent = talent; this.unlockLevel = unlockLevel; }
    }

    [Serializable]
    public sealed class TalentNumber
    {
        [SerializeField] private TalentValueSource source;
        [SerializeField] private StatType stat = StatType.Attack;
        [SerializeField] private string state;
        [SerializeField] private float multiplier = 1;
        [SerializeField] private float offset;
        [SerializeField] private bool clamp;
        [SerializeField] private Vector2 limits = new(0, 999999);
        public TalentValueSource Source => source;
        public StatType Stat => stat;
        public string State => state;
        public float Multiplier => multiplier;
        public float Offset => offset;
        public float Apply(float basis) => clamp ? Mathf.Clamp(basis * multiplier + offset, limits.x, limits.y) : basis * multiplier + offset;
    }

    [Serializable]
    public sealed class TalentCondition
    {
        [SerializeField] private TalentConditionKind kind;
        [SerializeField] private TalentTarget subject = TalentTarget.EventTarget;
        [SerializeField] private bool negate;
        [SerializeField] private TalentNumber number = new();
        [SerializeField] private TalentCompare comparison;
        [SerializeField] private float value;
        [SerializeField] private BuffConfig buff;
        [SerializeField] private SkillConfig skill;
        [SerializeField] private SkillKind skillKind;
        [SerializeField] private BattleActionOrigin origin;
        [SerializeField] private string tag;
        public TalentConditionKind Kind => kind;
        public TalentTarget Subject => subject;
        public bool Negate => negate;
        public TalentNumber Number => number;
        public TalentCompare Comparison => comparison;
        public float Value => value;
        public BuffConfig Buff => buff;
        public SkillConfig Skill => skill;
        public SkillKind SkillKind => skillKind;
        public BattleActionOrigin Origin => origin;
        public string Tag => tag;
    }

    [Serializable]
    public sealed class TalentConditionGroup
    {
        [SerializeField] private List<TalentCondition> all = new();
        public IReadOnlyList<TalentCondition> All => all;
    }

    [Serializable]
    public sealed class TalentStateDefinition
    {
        [SerializeField] private string key;
        [SerializeField, Min(0)] private int initial;
        [SerializeField, Min(1)] private int capacity = 5;
        [SerializeField] private TalentPeriod reset;
        public string Key => key;
        public int Initial => initial;
        public int Capacity => capacity;
        public TalentPeriod Reset => reset;
    }

    [Serializable]
    public sealed class TalentOperation
    {
        [SerializeField] private TalentOperationKind kind;
        [SerializeField] private TalentTarget target;
        [SerializeField] private TalentSort sort;
        [SerializeField, Min(0)] private int targetLimit;
        [SerializeField] private EffectConfig effect = new() { origin = EffectOrigin.Talent, stack = 1 };
        [SerializeField] private bool dynamicValue;
        [SerializeField] private TalentNumber number = new();
        [SerializeField] private string state;
        [SerializeField] private SkillConfig skill;
        [SerializeField] private BattleTargetFallback fallback = BattleTargetFallback.AutoSelectFirst;
        [SerializeField] private int priority = 100;
        public TalentOperationKind Kind => kind;
        public TalentTarget Target => target;
        public TalentSort Sort => sort;
        public int TargetLimit => targetLimit;
        public EffectConfig Effect => effect;
        public bool DynamicValue => dynamicValue;
        public TalentNumber Number => number;
        public string State => state;
        public SkillConfig Skill => skill;
        public BattleTargetFallback Fallback => fallback;
        public int Priority => priority;
    }

    [Serializable]
    public sealed class TalentRule
    {
        [SerializeField] private string key;
        [SerializeField] private TalentTrigger trigger;
        [SerializeField] private TalentRelation relation;
        [SerializeField] private int priority;
        [SerializeField, Range(0, 1)] private float chance = 1;
        [SerializeField] private TalentPeriod limitPeriod;
        [SerializeField, Min(1)] private int maxTriggers = 1;
        [SerializeField] private TalentPeriod deduplicate;
        [SerializeField] private List<TalentConditionGroup> any = new();
        [SerializeField] private List<TalentOperation> operations = new();
        public string Key => key;
        public TalentTrigger Trigger => trigger;
        public TalentRelation Relation => relation;
        public int Priority => priority;
        public float Chance => chance;
        public TalentPeriod LimitPeriod => limitPeriod;
        public int MaxTriggers => maxTriggers;
        public TalentPeriod Deduplicate => deduplicate;
        public IReadOnlyList<TalentConditionGroup> Any => any;
        public IReadOnlyList<TalentOperation> Operations => operations;
    }

    [CreateAssetMenu(menuName = "Battle/Talent", fileName = "Talent")]
    public sealed class BattleTalentConfig : ScriptableObject
    {
        [SerializeField] private string id;
        [SerializeField] private string displayName;
        [SerializeField, TextArea(3, 8)] private string designDescription;
        [SerializeField] private List<TalentStateDefinition> states = new();
        [SerializeField] private List<TalentRule> rules = new();
        [SerializeField] private bool authoringComplete;
        public string Id => id;
        public string DisplayName => displayName;
        public string DesignDescription => designDescription;
        public IReadOnlyList<TalentStateDefinition> States => states;
        public IReadOnlyList<TalentRule> Rules => rules;
        public bool IsDraft => rules.Count == 0 || !authoringComplete;
        public bool AuthoringComplete { get => authoringComplete; set => authoringComplete = value; }
        public void InitializeIdentity(string value, string name, string description)
        { id = value; displayName = name; designDescription = description; }
        public void Validate()
        {
            var keys = new HashSet<string>();
            foreach (var s in states)
                if (s == null || string.IsNullOrWhiteSpace(s.Key) || !keys.Add(s.Key) || s.Capacity < 1 || s.Initial < 0 || s.Initial > s.Capacity)
                    throw new InvalidOperationException("天赋计数配置无效：" + id);
            var ruleKeys = new HashSet<string>();
            foreach (var r in rules)
            {
                if (r == null || string.IsNullOrWhiteSpace(r.Key) || !ruleKeys.Add(r.Key) || r.Operations.Count == 0 || r.Chance < 0 || r.Chance > 1 || float.IsNaN(r.Chance) || r.LimitPeriod != TalentPeriod.None && r.MaxTriggers < 1)
                    throw new InvalidOperationException("天赋规则配置无效：" + id);
                int queued = 0;
                foreach (var op in r.Operations)
                {
                    if (op == null) throw new InvalidOperationException("天赋有空操作：" + id);
                    if (op.Kind == TalentOperationKind.FollowUp || op.Kind == TalentOperationKind.Counter)
                    { queued++; if (op.Skill == null || op.Skill.IsAuthoringDraft || op.Skill.effectConfigs == null || op.Skill.effectConfigs.Count == 0) throw new InvalidOperationException("天赋行动技能未完成：" + id); }
                    else if (op.Kind != TalentOperationKind.Effect && !keys.Contains(op.State ?? "")) throw new InvalidOperationException("天赋引用未知计数：" + id);
                    if (op.Number.Source == TalentValueSource.State && !keys.Contains(op.Number.State ?? "")) throw new InvalidOperationException("天赋数值引用未知计数：" + id);
                    if (op.Kind == TalentOperationKind.Effect && (op.Effect == null || !float.IsFinite(op.Effect.value) || op.Effect.effectType == EffectType.ApplyBuff && op.Effect.buff == null)) throw new InvalidOperationException("天赋效果无效：" + id);
                }
                if (queued > 1) throw new InvalidOperationException("每条天赋规则最多一个独立行动：" + id);
                foreach (var group in r.Any)
                {
                    if (group == null) throw new InvalidOperationException("天赋条件组为空：" + id);
                    foreach (var c in group.All)
                        if (c == null || c.Number.Source == TalentValueSource.State && !keys.Contains(c.Number.State ?? "") || c.Kind == TalentConditionKind.HasBuff && c.Buff == null || c.Kind == TalentConditionKind.SkillId && c.Skill == null)
                            throw new InvalidOperationException("天赋条件配置无效：" + id);
                }
            }
        }
    }
}
