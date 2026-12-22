namespace RogueTPS.Upgrades
{
    /// <summary>
    /// 武器类别（设计定稿 6 类 + Undefined）。专有增益按类别分槽保存，换到别的类别时休眠、换回即恢复。
    /// 只在数据里出现：代码里不要 switch 这个枚举，也不要用它的整数值或成员个数去定数组长度，
    /// 这样以后追加新类别时不会散落出一堆要改的地方。
    /// </summary>
    public enum WeaponType
    {
        Undefined = 0,
        Rifle,
        Pistol,
        Shotgun,
        Melee,
        Sniper,
        Explosive
    }
}
