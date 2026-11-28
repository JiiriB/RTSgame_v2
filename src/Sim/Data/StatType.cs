namespace Rts.Sim.Data
{
    /// <summary>Vlastnost jednotky, kterou může měnit buff nebo debuff (pole <c>stat</c>).</summary>
    public enum StatType
    {
        /// <summary><c>move_speed</c> – rychlost pohybu.</summary>
        MoveSpeed,

        /// <summary><c>damage</c> – poškození útoku.</summary>
        Damage,

        /// <summary><c>armor</c> – brnění.</summary>
        Armor,

        /// <summary><c>attack_cooldown</c> – prodleva mezi útoky.</summary>
        AttackCooldown,

        /// <summary><c>hp_regen</c> – regenerace životů.</summary>
        HpRegen,
    }
}
