namespace Application.DTO.Cycles;

public sealed record CloseWithExceptionsInput(int ExpectedVersion, RemarkExceptionInput[] Exceptions);
