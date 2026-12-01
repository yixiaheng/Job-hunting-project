using System.Collections.Generic;
using Battle.Events;
using Battle.Logic;
using Game;
using UnityEngine;

/// <summary>
/// 战斗时单元数据，不需要SO资产存储
/// </summary>
public class BattleUnit
{
    public string displayName;
    /// <summary>本次入场的等级；玩家由养成快照赋值，纯配置测试单位暂按1级。</summary>
    public int Level { get; internal set; } = 1;
    public Sprite Icon { get; internal set; }
    public ElementType element;
    public PathType path;
    public Faction faction;
    public int pos;
    public int maxHealth;
    public int currentHealth;
    public System.Guid BattleId { get; internal set; }
    public int shield;
    public bool IsActive => currentHealth > 0;
    public int attack;
    public int defence;
    public int speed;
    public float damageBonus;
    public BattleOffensiveStats OffensiveStats { get; private set; } = BattleOffensiveStats.Default;
    public float CritRate => OffensiveStats.CritRate;
    public float EffectiveCritRate => OffensiveStats.EffectiveCritRate;
    public float CritDamage => OffensiveStats.CritDamage;
    public float BreakEffect => OffensiveStats.BreakEffect;
    public float BreakEfficiencyBonus => OffensiveStats.BreakEfficiencyBonus;
    public float BreakEfficiencyMultiplier => OffensiveStats.BreakEfficiencyMultiplier;

    public float GetElementDamageBonus(ElementType damageElement) => OffensiveStats.ElementalDamage.Get(damageElement);

    /// <summary>只替换本单位的属性值，不修改UnitConfig或其他单位。</summary>
    public void SetOffensiveStats(BattleOffensiveStats value)
    {
        value.Validate();
        OffensiveStats = value;
    }

    public Game.Characters.CharacterTalent talent;
    internal readonly List<Battle.Logic.BattleTalentConfig> TalentAssets = new();
    internal bool UsesTalentAssets;
    public void SetTalentAssets(IEnumerable<Battle.Logic.BattleTalentConfig> definitions)
    { TalentAssets.Clear(); if (definitions != null) TalentAssets.AddRange(definitions); UsesTalentAssets = true; }
    public float talentValue;
    public float talentSecondary;
    public int talentEnergy;
    public int talentDuration;
    public bool ownsRuntimeSkills;
    public int currentEnergy;
    public int maxEnergy = 100;
    public double nextActionTime;   // 下次行动的时刻（绝对时间戳）

    public int tieBreaker;

    public List<SkillConfig> skills = new ();
    public SkillConfig talentAction;
    public bool ownsRuntimeTalentAction;

    public List<BuffInstance> buffs = new();

    public int SetEnergy(int value)
    {
        int previous = currentEnergy;
        currentEnergy = Mathf.Clamp(value, 0, Mathf.Max(1, maxEnergy));
        if (currentEnergy != previous)
        {
            Game.GameEvents.Battle.Publish(new EnergyChangedEvent(
                this, previous, currentEnergy, maxEnergy));
        }
        return currentEnergy - previous;
    }

    public int ChangeEnergy(int amount) => SetEnergy(currentEnergy + amount);

    public int TakeDamage(int amount)
    {
        DamageApplication application = ApplyDamage(amount);
        return application.HealthDamage;
    }

    public int Heal(int amount)
    {
        if (amount <= 0 || !IsActive) return 0;
        int before = currentHealth;
        currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
        int actual = currentHealth - before;
        if (actual > 0)
        {
            Game.GameEvents.Battle.Publish(new HealthChangedEvent(
                this, before, currentHealth, maxHealth));
        }
        return actual;
    }

    public DamageApplication ApplyDamage(int amount)
    {
        int previousHealth = currentHealth;
        int safeAmount = Mathf.Max(0, amount);
        int shieldDamage = Mathf.Min(shield, safeAmount);
        shield -= shieldDamage;
        int healthDamage = Mathf.Min(currentHealth, safeAmount - shieldDamage);
        currentHealth -= healthDamage;

        if (healthDamage > 0)
        {
            Game.GameEvents.Battle.Publish(new HealthChangedEvent(
                this, previousHealth, currentHealth, maxHealth));
        }

        return new DamageApplication(shieldDamage, healthDamage, previousHealth, currentHealth);
    }

    public int GetStat(StatType stat)
    {
        int baseStat = stat switch
        {
            StatType.Defence => defence,
            StatType.Speed => speed,
            StatType.Health => currentHealth,
            StatType.Attack => attack,
            _ => attack
        };

        float mod = 0f;
        foreach (var b in buffs)
        {
            if (b.config != null && b.config.stat == stat)
                mod += b.config.value * b.stacks * b.valueMultiplier;
        }
        return Mathf.Max(0, Mathf.RoundToInt(baseStat * (1f + mod)));
    }
    

}
