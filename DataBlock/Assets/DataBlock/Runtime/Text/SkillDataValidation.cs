using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class SkillTextConverter
{
    private static void MergeChoiceBuffDefinitions(SkillTextData data)
    {
        if (!data.Buffs.GroupBy(x => x.Name).Any(x => x.Count() > 1)) return;
        var buffs = new List<BuffDefinition>();
        foreach (BuffDefinition buff in data.Buffs)
        {
            int index = buffs.FindIndex(x => x.Name == buff.Name);
            if (index < 0) { buffs.Add(buff); continue; }
            BuffDefinition prior = buffs[index];
            if (!new HashSet<string>(prior.Categories, StringComparer.Ordinal).SetEquals(buff.Categories))
                throw new InvalidOperationException("選択肢の状態カテゴリーが一致しません：" + buff.Name);
            var priorTexts = BuffTexts(prior);
            var texts = BuffTexts(buff);
            // A repeated reminder can omit details, but cannot alter or combine
            // conflicting definitions. Keep one whole, most complete definition.
            if (ContainsBuffTexts(priorTexts, texts)) continue;
            if (ContainsBuffTexts(texts, priorTexts)) { buffs[index] = buff; continue; }
            throw new InvalidOperationException("選択肢の状態効果が一致しません：" + buff.Name);
        }
        data.Buffs = buffs;
    }

    private static bool ContainsBuffTexts(List<string> definition, List<string> reminder)
    {
        return reminder.GroupBy(x => x).All(x => definition.Count(y => y == x.Key) >= x.Count());
    }

    private static void CompleteSelectedSkillModifiers(SkillTextData data)
    {
        foreach (var skill in new[] { data.Skill }.Concat(data.Skill.Choices))
        {
            if (!skill.Effects.SelectMany(x => x.Contents).Any(x => x.Type == EffectContentType.DeclareSelectedSkill)) continue;
            Require(!skill.Effects.SelectMany(x => x.Contents).Any(x => x.Type == EffectContentType.SkillAttack || x.Type == EffectContentType.WeaponAttack));
            foreach (var content in skill.Overrides.Where(x => x.Type == EffectType.Critical && x.Triggers.Count == 0).SelectMany(x => x.Contents).Where(x => x.Type == EffectContentType.MultiplyPower))
                content.Type = EffectContentType.MultiplyDeclaredSkillPower;
        }
    }

    private static void ValidateAppliedBuffModifiers(SkillTextData data)
    {
        foreach (var skill in new[] { data.Skill }.Concat(data.Skill.Choices))
        foreach (var change in skill.Overrides.SelectMany(x => x.Contents).Where(x => x.Type == EffectContentType.SetBuffDamageMultiplier))
        {
            var p = Args(change.Parameters, 3, "SetBuffDamageMultiplier");
            BuffDefinition buff = data.Buffs.SingleOrDefault(x => x.Name == p[0]);
            Require(buff != null && buff.Overrides.Count == 1 && buff.Overrides[0].Contents.Count == 1);
            var value = buff.Overrides[0].Contents[0];
            Require(value.Type == EffectContentType.MultiplyDamageTaken && Args(value.Parameters, 2, "MultiplyDamageTaken")[0] == p[1]);
            Require(Matches(BuffTriggers(buff, buff.Overrides[0].Triggers), Trigger(TriggerTiming.IncomingDamage)));
            Require(skill.Effects.SelectMany(x => x.Contents).Any(x => x.Type == EffectContentType.ApplyBuff && x.Parameters[1] == p[0]));
        }
    }

    private static void CompleteAreaProgressModifiers(SkillTextData data)
    {
        foreach (var skill in new[] { data.Skill }.Concat(data.Skill.Choices).Concat(data.Summons))
        foreach (var content in skill.Overrides.SelectMany(x => x.Contents).Where(x => x.Type == EffectContentType.OptionalAreaProgressReduction))
        {
            if (content.Parameters.Count == 4 && content.Parameters[1] == "Unspecified" && content.Parameters[2] == "Unspecified")
            { content.Parameters[1] = "Any"; content.Parameters[2] = content.Parameters[0]; }
        }
    }

    private static void ValidateOptionalSpikeBuffReferences(SkillTextData data)
    {
        foreach (var skill in new[] { data.Skill }.Concat(data.Skill.Choices).Concat(data.Summons))
        foreach (var content in skill.Overrides.Where(e => e != null && e.Contents != null).SelectMany(e => e.Contents).Where(c => c != null && c.Type == EffectContentType.OptionalSpikeBuff))
        {
            var p = Args(content.Parameters, 5, "OptionalSpikeBuff");
            Require(data.Buffs.Count(s => s.Name == p[3]) == 1);
        }
    }

    private static void ValidateStackBuffReferences(SkillTextData data)
    {
        foreach (var buff in data.Buffs)
        foreach (var content in buff.Effects.SelectMany(e => e.Contents).Where(c => c.Type == EffectContentType.UseBuffDefinitionAtStacks))
        {
            var p = Args(content.Parameters, 5, "UseBuffDefinitionAtStacks");
            var target = data.Buffs.SingleOrDefault(s => s.Name == p[2]);
            Require(target != null && target != buff);
            Require(!target.Effects.SelectMany(e => e.Contents).Any(c => c.Type == EffectContentType.UseBuffDefinitionAtStacks));
        }
        foreach (var content in data.Skill.Effects.SelectMany(e => e.Contents).Where(c => c.Type == EffectContentType.TransformAtStacks))
            Require(data.Buffs.Any(s => s.Name == content.Parameters[6]));
    }

    private static void CompleteStackBuffReferences(SkillTextData data)
    {
        for (int i = 0; i < data.Buffs.Count; i++)
        foreach (var content in data.Buffs[i].Effects.SelectMany(e => e.Contents).Where(c => c.Type == EffectContentType.UseBuffDefinitionAtStacks))
        {
            if (content.Parameters[2] != "NextDefinition") continue;
            Require(i + 1 < data.Buffs.Count); content.Parameters[2] = data.Buffs[i + 1].Name;
        }
    }

    private static void ValidateBuffSkillReferences(SkillTextData data)
    {
        foreach (var skill in new[] { data.Skill }.Concat(data.Skill.Choices))
        {
            foreach (var change in skill.Overrides.SelectMany(x => x.Contents).Where(x => x.Type == EffectContentType.SetDelayedBuffSkillValue))
                Require(data.Buffs.Any(s => s.Name == change.Parameters[0] && s.Effects.SelectMany(e => e.Contents).Any(c => c.Type == EffectContentType.ReceiveDelayedEnemyTurnAttack)) &&
                    skill.Effects.SelectMany(e => e.Contents).Any(c => c.Type == EffectContentType.ApplyBuff && c.Parameters[1] == change.Parameters[0]));
            foreach (var content in skill.Overrides.SelectMany(x => x.Contents).Where(x => x.Type == EffectContentType.MultiplyBuffAttackPower))
            {
                var p = Args(content.Parameters, 2, "MultiplyBuffAttackPower");
                Require(data.Buffs.Any(x => x.Name == p[0] && x.Effects.SelectMany(e => e.Contents).Any(c => c.Type == EffectContentType.DelayedBuffAttack)));
                Require(skill.Effects.SelectMany(x => x.Contents).Any(x => x.Type == EffectContentType.ApplyBuff && x.Parameters[1] == p[0]));
            }
            foreach (var content in skill.Effects.SelectMany(x => x.Contents).Where(x => x.Type == EffectContentType.ApplySelectedSkillBuff))
                Require(data.Buffs.Any(x => x.Name == content.Parameters[1] && x.Effects.SelectMany(e => e.Contents).Any(c => c.Type == EffectContentType.ProhibitSelectedSkill)));
            foreach (var content in skill.Overrides.SelectMany(x => x.Contents).Where(x => x.Type == EffectContentType.SetBuffControlLimit))
            {
                Require(data.Buffs.Any(x => x.Name == content.Parameters[0] && x.Effects.SelectMany(e => e.Contents).Count(c => c.Type == EffectContentType.GrantActionControl) == 1));
                Require(skill.Effects.SelectMany(x => x.Contents).Any(x => x.Type == EffectContentType.ApplyBuff && x.Parameters[1] == content.Parameters[0]));
            }
        }
        foreach (var buff in data.Buffs.Where(x => x.Effects.SelectMany(e => e.Contents).Any(c => c.Type == EffectContentType.DelayedBuffAttack)))
            Require(new[] { data.Skill }.Concat(data.Skill.Choices).Any(s => s.Effects.SelectMany(e => e.Contents).Any(c => c.Type == EffectContentType.ApplyBuff && c.Parameters[0] == "Self" && c.Parameters[1] == buff.Name)));
    }

    private static void CompleteDelayedAttackModifiers(SkillTextData data)
    {
        foreach (var skill in new[] { data.Skill }.Concat(data.Skill.Choices))
        {
            var delayed = skill.Effects.Where(e => e.Type == EffectType.Active).SelectMany(e => e.Contents)
                .Where(c => c.Type == EffectContentType.ApplyBuff).Select(c => c.Parameters[1])
                .Where(n => data.Buffs.Any(s => s.Name == n && s.Effects.SelectMany(e => e.Contents).Any(c => c.Type == EffectContentType.ReceiveDelayedEnemyTurnAttack))).Distinct().ToList();
            if (delayed.Count == 1 && !skill.Effects.SelectMany(e => e.Contents).Any(HasRuleSkillValue))
                foreach (var spike in skill.Overrides.Where(o => IsSpikeStage(o.Type) && o.Triggers.Count == 0).SelectMany(o => o.Contents).Where(c => c.Type == EffectContentType.SetSkillValue))
                {
                    spike.Type = EffectContentType.SetDelayedBuffSkillValue;
                    spike.Parameters.Insert(0, delayed[0]);
                }
            var names = skill.Effects.Where(e => e.Type == EffectType.Active).SelectMany(e => e.Contents)
                .Where(c => c.Type == EffectContentType.ApplyBuff && data.Buffs.Any(s => s.Name == c.Parameters[1] && s.Effects.SelectMany(e => e.Contents).Any(x => x.Type == EffectContentType.DelayedBuffAttack)))
                .Select(c => c.Parameters[1]).ToList();
            if (names.Count == 0) continue;
            foreach (var content in skill.Overrides.Where(x => x.Type == EffectType.Critical && x.Triggers.Count == 0).SelectMany(x => x.Contents).Where(x => x.Type == EffectContentType.MultiplyPower))
            {
                Require(names.Count == 1 && !skill.Effects.SelectMany(x => x.Contents).Any(x => x.Type == EffectContentType.SkillAttack || x.Type == EffectContentType.WeaponAttack));
                string factor = Args(content.Parameters, 1, "MultiplyPower")[0];
                content.Type = EffectContentType.MultiplyBuffAttackPower;
                content.Parameters = new List<string> { names[0], factor };
            }
        }
    }

}
