namespace AL.Session.Contracts;

public sealed record TerminalDomainSnapshot(string Id, int SlotLimit, int ReservedSlots, int EffectiveSlotLimit);

public sealed record TerminalDomainsSnapshot(int RootSlotLimit, int RootReservedSlots,
    TerminalDomainSnapshot[] Domains);
