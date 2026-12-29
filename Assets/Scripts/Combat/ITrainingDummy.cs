namespace RogueTPS.Combat
{
    /// <summary>
    /// 训练假人标记接口：远程弹丸直击允许对其触发暴击判定，但不代表它是敌人。
    /// 实现者仍不享受按敌人层计算的压制/聚焦倍率、1.5 倍弱点与击杀账本（近战也未扩展对它的暴击）。
    /// </summary>
    public interface ITrainingDummy
    {
    }
}
