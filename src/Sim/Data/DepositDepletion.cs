namespace Rts.Sim.Data
{
    /// <summary>
    /// Co se stane s ložiskem, když z něj dojde surovina (CLAUDE.md, „Ložiska surovin“).
    /// </summary>
    public enum DepositDepletion
    {
        /// <summary>Ložisko zmizí z mapy a uvolní dlaždice (strom – otevře se cesta).</summary>
        Remove,

        /// <summary>Ložisko zůstane a dál blokuje, jen z něj nejde nic získat (naleziště dračího skla).</summary>
        Remain,
    }
}
