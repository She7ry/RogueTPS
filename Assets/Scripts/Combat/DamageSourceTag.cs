namespace RogueTPS.Combat
{
    /// <summary>
    /// 伤害来源标签：用于击杀归因（解锁条件统计、召唤物击杀判定等）。
    /// 默认武器直击走 Weapon；溅射/爆炸走 Splash；近战走 Melee；技能/装备走 Skill；召唤物走 Summon；持续伤害走 Dot；环境物走 Environment。
    /// </summary>
    public enum DamageSourceTag
    {
        Unknown,
        Weapon,
        Melee,
        Splash,
        Explosion,
        Skill,
        Summon,
        Dot,
        Environment,
        Thorns,
        Reaction
    }
}
