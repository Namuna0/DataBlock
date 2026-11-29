using System;
using System.Collections.Generic;

[Serializable]
public sealed class TitleTextData
{
    public SkillTextData Definition = new SkillTextData();
    public string Rarity = "";
    public List<ProfileBonus> AbilityBonuses = new List<ProfileBonus>();
    public List<ProfileBonus> ElementBonuses = new List<ProfileBonus>();
    public string WeaponPowerFormula = "";
    public List<SkillTextData> Skills = new List<SkillTextData>();
}
