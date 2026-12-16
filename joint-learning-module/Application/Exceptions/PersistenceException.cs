namespace Application.Exceptions;

public sealed class PersistenceException(Exception innerException)
    : Exception("Не удалось сохранить изменения.", innerException);
