using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class TitleTextConverter
{
    private const string Separator = "――――――――――――――――";
    private static readonly Regex GrantedSkill =
        DataBlockText.GetRegex(@"^●\s*スキル[：:]\s*(《[^《》]+》)$");

    internal static bool HasTitleCategory(string line) =>
        line.StartsWith("〈", StringComparison.Ordinal) && DataBlockText.GetRegex(@"(?:〈|[,，、]\s*)称号(?=[,，、〉])").IsMatch(line);

    private static List<string> Blocks(string text) => DataBlockText.ReadBlocks(DataBlockText.NormalizeBreaks(text),
        "称号", keepFences: false, splitPlain: plain => DataBlockText.SplitPlainByCategory(plain, HasTitleCategory));

    public static TitleTextData Parse(string text)
    {
        var blocks = Blocks(text);
        if (blocks.Count != 1) throw new InvalidOperationException("称号を1件指定してください。");
        return ParseBlock(blocks[0]);
    }

    public static string Normalize(string text) => string.Join("\n\n", Blocks(text).Select(block => Build(ParseBlock(block))));

    private static TitleTextData ParseBlock(string block)
    {
        var data = new TitleTextData();
        var body = new List<string>();
        List<string> granted = null;
        var metadata = new HashSet<string>();
        string[] lines = block.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (DataBlockText.GetRegex(@"^―{8,}$").IsMatch(line))
            {
                body.AddRange(lines.Skip(i));
                break;
            }
            var skill = GrantedSkill.Match(line);
            if (skill.Success)
            {
                if (granted != null) data.Skills.Add(SkillTextConverter.Parse(string.Join("\n", granted)));
                granted = new List<string> { skill.Groups[1].Value };
                continue;
            }
            if (granted != null) { granted.Add(line); continue; }

            var field = DataBlockText.GetRegex(@"^【(レアリティ|称号能力値|称号属性値|武器威力)】(.*)$").Match(line);
            if (field.Success)
            {
                string key = field.Groups[1].Value;
                string value = field.Groups[2].Value.Trim();
                if (!metadata.Add(key) || value.Length == 0)
                    throw new InvalidOperationException("称号の" + key + "が空欄または重複しています。");
                switch (key)
                {
                    case "レアリティ": data.Rarity = value; break;
                    case "武器威力": data.WeaponPowerFormula = value; break;
                    case "称号能力値": data.AbilityBonuses = SkillTextConverter.ProfileBonuses(value, false); break;
                    case "称号属性値": data.ElementBonuses.AddRange(SkillTextConverter.ProfileBonuses(value, false)); break;
                }
                continue;
            }
            var bonus = DataBlockText.GetRegex(@"^【パッシブ(?:スキル|効果)】([^【】\s,、]+)属性の称号属性値が([+-][0-9]+)加算される。?$").Match(line);
            if (bonus.Success)
            {
                data.ElementBonuses.AddRange(SkillTextConverter.ProfileBonuses(bonus.Groups[1].Value + bonus.Groups[2].Value, false));
                continue;
            }
            body.Add(line);
        }
        if (granted != null) data.Skills.Add(SkillTextConverter.Parse(string.Join("\n", granted)));
        data.Definition = SkillTextConverter.Parse(string.Join("\n", body));
        Build(data);
        return data;
    }

    public static string Build(TitleTextData data)
    {
        if (data?.Definition?.Skill?.Categories == null || !data.Definition.Skill.Categories.Contains("称号") || data.Skills == null)
            throw new InvalidOperationException("〈称号〉のデータを指定してください。");
        var lines = SkillTextConverter.BodyText(data.Definition).Split('\n').ToList();
        var fields = new List<string>();
        void Field(string key, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            if (value.Trim() != value || value.IndexOfAny(new[] { '\n', '\r' }) >= 0)
                throw new InvalidOperationException("称号の" + key + "を1行で指定してください。");
            fields.Add("【" + key + "】" + value);
        }
        Field("レアリティ", data.Rarity);
        Field("称号能力値", SkillTextConverter.ProfileBonusText(data.AbilityBonuses, false));
        Field("称号属性値", SkillTextConverter.ProfileBonusText(data.ElementBonuses, false));
        Field("武器威力", data.WeaponPowerFormula);
        lines.InsertRange(2, fields);
        int end = lines.IndexOf(Separator);
        if (end < 0) end = lines.Count;
        var result = new StringBuilder();
        result.AppendLine("```").AppendLine(string.Join("\n", lines.Take(end)));
        foreach (var skill in data.Skills)
        {
            if (skill?.Skill == null || !string.IsNullOrEmpty(skill.Skill.Flavor))
                throw new InvalidOperationException("称号スキルの説明文は称号本体のフレーバー欄に記載してください。");
            SkillTextConverter.WriteGrantedSkill(result, skill);
        }
        if (end < lines.Count) result.AppendLine(string.Join("\n", lines.Skip(end)));
        return result.Append("```").ToString().Replace("\r\n", "\n");
    }
}
