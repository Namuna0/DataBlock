using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

internal sealed class TitleTextConverterTests
{
    private const string Title = "《潮風》\n〈称号, 魔法武器〉\n【称号属性値】水+10\n【武器威力】[スキル値]+1d100*[魔力B]";

    [Test]
    public void CsvRecognizesTitlesBeforeWeaponsAndKeepsFlavorOnlyTitles()
    {
        string csv = "\"" + Title + "\"\n\"《旅の証》\n〈称号〉\n――――――――――――――――\n最初の旅の記念。\"";
        var cells = RulebookCsv.Read(new StringReader(csv)).ToList();
        Assert.That(cells.Count, Is.EqualTo(2));
        var data = (TitleTextData)cells[0].Data;
        Assert.That(data.WeaponPowerFormula, Is.EqualTo("[スキル値]+1d100*[魔力B]"));
        data.ElementBonuses[0].Amount = 25;
        string text = TitleTextConverter.Build(data);
        Assert.That(TitleTextConverter.Parse(text).ElementBonuses.Single().Amount, Is.EqualTo(25));
        var second = (TitleTextData)cells[1].Data;
        Assert.That(second.Rarity, Is.Empty);
        Assert.That(second.Definition.Skill.Flavor, Is.EqualTo("最初の旅の記念。"));
        string both = TitleTextConverter.Normalize(Title + "\n《旅の証》\n〈称号〉");
        Assert.That(TitleTextConverter.Normalize(both), Is.EqualTo(both));
    }

    [Test]
    public void GrantedSkillNamesCanMatchTheTitleAndDefinitionsExportOnce()
    {
        string text = Title + "\n●スキル：《潮風》\n【消費リソース】《波》スタック-3\n【アクティブ効果】味方全体は《潮の癒し》状態になる。"
            + "\n潮の癒し：ターン開始時に自身のHPを最大値の5%回復する。\n――――――――――――――――\n一段落。\n\n二段落。";
        var data = TitleTextConverter.Parse(text);
        var skill = data.Skills.Single();
        Assert.That(skill.Skill.Name, Is.EqualTo(data.Definition.Skill.Name));
        Assert.That(skill.Skill.Costs.Single().Kind, Is.EqualTo(CostKind.NamedStack));
        Assert.That(skill.Skill.Costs.Single().Amount, Is.EqualTo(3));
        Assert.That(skill.States.Single().Name, Is.EqualTo("潮の癒し"));
        Assert.That(data.Definition.Skill.Flavor, Is.EqualTo("一段落。\n\n二段落。"));
        string rebuilt = TitleTextConverter.Build(data);
        Assert.That(TitleTextConverter.Normalize(rebuilt), Is.EqualTo(rebuilt));
        data.Definition.States.Add(skill.States.Single());
        data.Definition.Summons.Add(new SummonedEntityDefinition { Name = "水鳥" });
        var export = new DataBlockJsonExport();
        var main = export.Main(data);
        Assert.That(main.ToJsonString(), Does.Not.Contain("\"States\"").And.Not.Contain("\"Summons\""));
        Assert.That(export.States.ToArray().Count, Is.EqualTo(1));
        Assert.That((string)export.Summons.ToArray()[0]["Name"], Is.EqualTo("水鳥"));
    }

    [Test]
    public void InvalidClassificationAndDuplicateMetadataAreReported()
    {
        Assert.Throws<InvalidOperationException>(() => TitleTextConverter.Parse(Title.Replace("称号, ", "")));
        Assert.Throws<InvalidOperationException>(() => TitleTextConverter.Parse(Title + "\n【称号属性値】風+20"));
    }
}
