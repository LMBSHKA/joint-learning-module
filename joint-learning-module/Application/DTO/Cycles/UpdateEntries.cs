namespace Application.DTO.Cycles;

public sealed record UpdateEntries(int ExpectedVersion, EntryInput[] Entries);
