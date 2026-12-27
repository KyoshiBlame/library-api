namespace Library.Domain;

public sealed class ConflictException(string message) : Exception(message);
public sealed class MissingException(string message) : Exception(message);
public sealed class ValidationException(string message) : Exception(message);
public sealed class AccessDeniedException() : Exception("Нет доступа к чужой записи.");
public sealed class LoginException() : Exception("Неверный email или пароль.");
public sealed class ExternalServiceException(Exception cause)
    : Exception("Не удалось получить данные Open Library.", cause);
