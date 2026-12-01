using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Battle.Logic
{
    /// <summary>Per-battle, deterministic passive state. Presentation never publishes these facts.</summary>
    public sealed class BattleReactionEngine
    {
        private sealed class Instance
        {
            internal BattleUnit Owner;
            internal BattleTalentConfig Config;
            internal int Order;
            internal readonly Dictionary<string, int> States = new();
            internal readonly Dictionary<string, int> Uses = new();
            internal readonly HashSet<string> Pending = new();
            internal int Turn;
        }
        private sealed class Fact
        {
            internal TalentTrigger Trigger;
            internal BattleUnit Source, Target;
            internal int Amount, Attack;
            internal BuffConfig Buff;
            internal ActionResolution Resolution;
            internal string[] Path = Array.Empty<string>();
            internal BattleUnit Subject => Trigger == TalentTrigger.Damage ? Target : Source;
        }
        private readonly BattleFlow flow;
        private readonly EffectService effects;
        private readonly List<Instance> instances = new();
        private readonly Queue<Fact> facts = new();
        private readonly List<string> trace = new();
        private readonly System.Random random;
        private bool draining, started;
        private int wave, commands;
        private int currentAttack;
        private Fact active;
        private ActionResolution context;
        private string[] rootPath = Array.Empty<string>();
        public IReadOnlyList<string> Trace => trace.AsReadOnly();
        public BattleReactionEngine(BattleFlow flow, EffectService effects, int seed = 173)
        { this.flow = flow; this.effects = effects; random = new System.Random(seed); }

        private void Log(string text)
        { if (trace.Count >= 1000) trace.RemoveAt(0); trace.Add(text); }

        internal void Begin(ActionResolution resolution, BattleActionRequest request)
        {
            context = resolution; rootPath = request?.ReactionPath ?? Array.Empty<string>(); commands = 0;
            RegisterUnits();
            if (!started)
            {
                started = true; wave = 1;
                foreach (var u in flow.Units) Publish(TalentTrigger.BattleStart, u, u);
                foreach (var u in flow.Units) Publish(TalentTrigger.WaveStart, u, u);
            }
        }
        internal void End() { context = null; rootPath = Array.Empty<string>(); }
        private void RegisterUnits()
        {
            foreach (var owner in flow.Units)
            {
                for (int i = 0; i < owner.TalentAssets.Count; i++)
                {
                    var config = owner.TalentAssets[i];
                    if (config == null || config.IsDraft || instances.Any(x => x.Owner == owner && x.Order == i)) continue;
                    config.Validate();
                    var instance = new Instance { Owner = owner, Config = config, Order = i };
                    foreach (var s in config.States) instance.States.Add(s.Key, s.Initial);
                    instances.Add(instance);
                }
            }
        }
        internal void NextWave()
        {
            if (!started) return;
            wave++; RegisterUnits(); Reset(TalentPeriod.Wave, null);
            // Wave facts are deferred until the next action has a record to own the results.
            foreach (var u in flow.Units) facts.Enqueue(new Fact { Trigger = TalentTrigger.WaveStart, Source = u, Target = u });
        }
        internal void TurnStart(BattleUnit owner)
        {
            foreach (var i in instances.Where(x => x.Owner == owner)) i.Turn++;
            Reset(TalentPeriod.OwnerTurn, owner); Publish(TalentTrigger.TurnStart, owner, owner);
        }
        internal void AttackStart(int group) { currentAttack = group; Reset(TalentPeriod.Attack, null); }
        internal void ActionStart() => Reset(TalentPeriod.Action, null);
        private void Reset(TalentPeriod period, BattleUnit owner)
        {
            foreach (var i in instances.Where(x => owner == null || x.Owner == owner))
                foreach (var s in i.Config.States.Where(s => s.Reset == period)) i.States[s.Key] = s.Initial;
        }
        internal void Publish(TalentTrigger trigger, BattleUnit source, BattleUnit target, int amount = 0, BuffConfig buff = null, int attack = 0)
        {
            facts.Enqueue(new Fact { Trigger = trigger, Source = source, Target = target, Amount = amount, Buff = buff,
                Resolution = context, Attack = attack == 0 ? currentAttack : attack, Path = active?.Path ?? rootPath });
            if (draining || context == null) return;
            draining = true;
            try
            {
                while (facts.Count > 0)
                {
                    var fact = facts.Dequeue(); fact.Resolution ??= context;
                    var entries = instances.Where(i => i.Owner.IsActive).SelectMany(i => i.Config.Rules.Select((r, n) => (i, r, n)))
                        .Where(x => x.r.Trigger == fact.Trigger).OrderByDescending(x => x.r.Priority)
                        .ThenBy(x => x.i.Owner.tieBreaker).ThenBy(x => x.i.Owner.pos).ThenBy(x => x.i.Order).ThenBy(x => x.n).ToArray();
                    foreach (var entry in entries) Evaluate(entry.i, entry.r, fact);
                }
            }
            finally { active = null; draining = false; }
        }

        private string Period(Instance i, TalentPeriod p, Fact f) => p switch
        {
            TalentPeriod.Attack => "a" + flow.ActionSequence + ":" + f.Attack,
            TalentPeriod.Action => "c" + flow.ActionSequence,
            TalentPeriod.OwnerTurn => "t" + i.Turn,
            TalentPeriod.Wave => "w" + wave,
            _ => "battle"
        };
        private void Evaluate(Instance i, TalentRule r, Fact f)
        {
            string identity = i.Owner.tieBreaker + ":" + i.Owner.pos + ":" + i.Config.Id + ":" + i.Order + ":" + r.Key;
            if (f.Path.Contains(identity) || i.Pending.Contains(r.Key)) return;
            var subject = f.Subject;
            bool relation = r.Relation == TalentRelation.Any || subject != null && (r.Relation == TalentRelation.Self ? subject == i.Owner
                : r.Relation == TalentRelation.Ally ? subject.faction == i.Owner.faction && subject != i.Owner : subject.faction != i.Owner.faction);
            if (!relation) return;
            string limit = r.Key + ":limit:" + Period(i, r.LimitPeriod, f), dedup = r.Key + ":once:" + Period(i, r.Deduplicate, f);
            int used = i.Uses.TryGetValue(limit, out var count) ? count : 0;
            if (r.LimitPeriod != TalentPeriod.None && used >= r.MaxTriggers || r.Deduplicate != TalentPeriod.None && i.Uses.ContainsKey(dedup)) return;
            bool conditions = r.Any.Count == 0 || r.Any.Any(g => g.All.All(c => Condition(i, c, f)));
            Log($"{i.Owner.displayName}/{i.Config.Id}/{r.Key} {f.Trigger}: conditions={conditions}");
            if (!conditions || r.Chance <= 0 || r.Chance < 1 && random.NextDouble() >= r.Chance) return;
            if (f.Path.Length >= 16 || ++commands > 256) { Log("ERROR: reaction chain limit reached"); facts.Clear(); return; }
            var previous = active;
            active = new Fact { Path = f.Path.Concat(new[] { identity }).ToArray(), Resolution = f.Resolution, Attack = f.Attack };
            var queued = new List<BattleActionRequest>();
            var spent = new Dictionary<string, int>();
            // Queue first: invalid requests must not consume state or quota.
            foreach (var op in r.Operations.Where(o => o.Kind == TalentOperationKind.FollowUp || o.Kind == TalentOperationKind.Counter))
            {
                if (op.Skill == null) { active = previous; return; }
                var target = Targets(i, op.Target, f).Where(u => u.IsActive).OrderBy(u => u.pos).FirstOrDefault();
                if (op.Skill == null) { active = previous; return; }
                if (target == null && op.Fallback == BattleTargetFallback.AutoSelectFirst)
                    target = flow.Units.Where(u => u.IsActive && (op.Skill.targetSide == TargetSide.OurSide ? u.faction == i.Owner.faction : u.faction != i.Owner.faction)).OrderBy(u => u.pos).FirstOrDefault();
                if (op.Skill == null || op.Skill.IsAuthoringDraft || target == null) { active = previous; return; }
                var request = flow.QueueTalentAction(i.Owner, op.Skill, target, op.Kind == TalentOperationKind.Counter ? BattleActionOrigin.Counter : BattleActionOrigin.FollowUp, op.Priority, op.Fallback, active.Path);
                if (request == null) { active = previous; return; }
                queued.Add(request);
            }
            foreach (var op in r.Operations.Where(o => o.Kind == TalentOperationKind.ConsumeState))
                if (i.States.GetValueOrDefault(op.State ?? "") < Mathf.Max(0, Mathf.RoundToInt(Number(i, op.Number, f, f.Target))))
                { foreach (var request in queued) flow.CancelQueuedAction(request.RequestId); active = previous; return; }
            if (r.LimitPeriod != TalentPeriod.None) i.Uses[limit] = used + 1;
            if (r.Deduplicate != TalentPeriod.None) i.Uses[dedup] = 1;
            foreach (var op in r.Operations)
            {
                if (op.Kind == TalentOperationKind.FollowUp || op.Kind == TalentOperationKind.Counter) continue;
                if (op.Kind != TalentOperationKind.Effect)
                {
                    int before = i.States[op.State];
                    int amount = Mathf.Max(0, Mathf.RoundToInt(Number(i, op.Number, f, f.Target)));
                    var declaration = i.Config.States.First(s => s.Key == op.State);
                    int after = op.Kind == TalentOperationKind.SetState ? amount : op.Kind == TalentOperationKind.AddState ? before + amount : before - amount;
                    i.States[op.State] = Mathf.Clamp(after, 0, declaration.Capacity);
                    if (op.Kind == TalentOperationKind.ConsumeState) spent[op.State] = spent.GetValueOrDefault(op.State) + before - i.States[op.State];
                    Log($"{i.Config.Id}/{op.State}: {before} -> {i.States[op.State]}");
                    if (before != i.States[op.State]) Publish(TalentTrigger.StateChanged, i.Owner, i.Owner, i.States[op.State] - before);
                    continue;
                }
                var targets = Sort(Targets(i, op.Target, f).Where(u => u.IsActive), op.Sort).ToArray();
                if (op.TargetLimit > 0) targets = targets.Take(op.TargetLimit).ToArray();
                foreach (var target in targets)
                {
                    if (++commands > 256) { Log("ERROR: command budget exceeded"); facts.Clear(); break; }
                    var e = JsonUtility.FromJson<EffectConfig>(JsonUtility.ToJson(op.Effect));
                    e.origin = EffectOrigin.Talent; e.key = i.Config.Id + "." + r.Key;
                    if (op.DynamicValue) e.value = Number(i, op.Number, f, target);
                    // Passive results do not consume a primary skill's presentation effect group.
                    int group = context?.ActiveEffectGroup ?? -1;
                    if (context != null) context.ActiveEffectGroup = -1;
                    effects.Execute(i.Owner, new[] { target }, e, context);
                    if (context != null) context.ActiveEffectGroup = group;
                }
            }
            if (queued.Count > 0)
            {
                i.Pending.Add(r.Key);
                int remaining = queued.Count; bool allSucceeded = true;
                Action<bool> release = success =>
                {
                    allSucceeded &= success; if (--remaining > 0) return;
                    i.Pending.Remove(r.Key);
                    if (allSucceeded) return;
                    if (r.LimitPeriod != TalentPeriod.None) i.Uses[limit] = Math.Max(0, i.Uses.GetValueOrDefault(limit) - 1);
                    i.Uses.Remove(dedup);
                    foreach (var pair in spent)
                    { var d = i.Config.States.First(s => s.Key == pair.Key); i.States[pair.Key] = Math.Min(d.Capacity, i.States[pair.Key] + pair.Value); }
                    Log(i.Config.Id + "/" + r.Key + ": cancelled reservation released");
                };
                foreach (var request in queued) request.ReactionReleased = release;
            }
            active = previous;
        }

        private float Number(Instance i, TalentNumber n, Fact f, BattleUnit target)
        {
            float basis = n.Source switch
            {
                TalentValueSource.OwnerStat => i.Owner.GetStat(n.Stat),
                TalentValueSource.EventSourceStat => f.Source?.GetStat(n.Stat) ?? 0,
                TalentValueSource.TargetStat => target?.GetStat(n.Stat) ?? 0,
                TalentValueSource.OwnerHealthRatio => (float)i.Owner.currentHealth / Math.Max(1, i.Owner.maxHealth),
                TalentValueSource.TargetHealthRatio => target == null ? 0 : (float)target.currentHealth / Math.Max(1, target.maxHealth),
                TalentValueSource.OwnerMissingHealth => i.Owner.maxHealth - i.Owner.currentHealth,
                TalentValueSource.EventAmount => f.Amount,
                TalentValueSource.State => i.States.GetValueOrDefault(n.State ?? ""),
                TalentValueSource.AffectedCount => f.Resolution?.Damaged.Count ?? 0,
                TalentValueSource.HealedCount => f.Resolution?.Healed.Count ?? 0,
                _ => 1
            };
            return n.Apply(basis);
        }
        private bool Condition(Instance i, TalentCondition c, Fact f)
        {
            var target = Targets(i, c.Subject, f).FirstOrDefault();
            var record = f.Resolution?.Record;
            bool result = c.Kind switch
            {
                TalentConditionKind.Number => Compare(Number(i, c.Number, f, target), c.Value, c.Comparison),
                TalentConditionKind.HasBuff => target != null && target.buffs.Any(b => b.config == c.Buff && b.stacks >= c.Value),
                TalentConditionKind.SkillKind => record?.Skill != null && record.Skill.kind == c.SkillKind,
                TalentConditionKind.ActionOrigin => record?.Origin == c.Origin,
                TalentConditionKind.SkillId => record?.Skill != null && c.Skill != null && record.Skill.id == c.Skill.id,
                TalentConditionKind.SkillTag => record?.Skill != null && record.Skill.Tags.Contains(c.Tag),
                TalentConditionKind.TargetAlive => target != null && target.IsActive,
                TalentConditionKind.AppliedDebuff => f.Buff != null ? f.Buff.isDebuff : f.Resolution?.AppliedDebuff == true,
                TalentConditionKind.AffectedAlly => f.Resolution?.AffectedAlly == true,
                TalentConditionKind.Killed => f.Resolution?.Killed == true,
                _ => false
            };
            return c.Negate ? !result : result;
        }
        private static bool Compare(float a, float b, TalentCompare op) => op switch
        { TalentCompare.LessOrEqual => a <= b, TalentCompare.Equal => Mathf.Approximately(a, b), TalentCompare.Greater => a > b, TalentCompare.Less => a < b, TalentCompare.NotEqual => !Mathf.Approximately(a, b), _ => a >= b };
        private IEnumerable<BattleUnit> Targets(Instance i, TalentTarget kind, Fact f)
        {
            IEnumerable<BattleUnit> result = kind switch
            {
                TalentTarget.Owner => new[] { i.Owner }, TalentTarget.EventSource => new[] { f.Source }, TalentTarget.EventTarget => new[] { f.Target },
                TalentTarget.MainTarget => new[] { f.Resolution?.Record?.MainTarget },
                TalentTarget.Affected => f.Resolution == null ? Enumerable.Empty<BattleUnit>() : f.Resolution.Damaged.Concat(f.Resolution.Healed),
                TalentTarget.Allies => flow.Units.Where(u => u.faction == i.Owner.faction),
                TalentTarget.OtherAllies => flow.Units.Where(u => u.faction == i.Owner.faction && u != i.Owner),
                TalentTarget.Healed => f.Resolution == null ? Enumerable.Empty<BattleUnit>() : f.Resolution.Healed,
                TalentTarget.Enemies => flow.Units.Where(u => u.faction != i.Owner.faction),
                TalentTarget.AdjacentEnemies => flow.Units.Where(u => u.faction != i.Owner.faction && f.Target != null && Math.Abs(u.pos - f.Target.pos) <= 1),
                _ => Enumerable.Empty<BattleUnit>()
            };
            return result.Where(u => u != null).Distinct();
        }
        private static IOrderedEnumerable<BattleUnit> Sort(IEnumerable<BattleUnit> units, TalentSort sort) => sort switch
        { TalentSort.LowestHealth => units.OrderBy(u => (float)u.currentHealth / Math.Max(1, u.maxHealth)).ThenBy(u => u.pos), TalentSort.HighestHealth => units.OrderByDescending(u => (float)u.currentHealth / Math.Max(1, u.maxHealth)).ThenBy(u => u.pos), _ => units.OrderBy(u => u.pos) };

        public int State(BattleUnit owner, BattleTalentConfig config, string key) => instances.FirstOrDefault(i => i.Owner == owner && i.Config == config)?.States.GetValueOrDefault(key) ?? 0;
    }
}
