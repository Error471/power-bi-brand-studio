namespace BrandStudio.Core.Common;

/// <summary>Códigos de error funcionales. Se traducen a mensajes localizados en la interfaz.</summary>
public enum ErrorCode
{
    Unknown,
    FileNotFound,
    FileLocked,
    UnsupportedFormat,
    CorruptFile,
    EncryptedOrProtected,
    InsufficientDiskSpace,
    InvalidProfile,
    InvalidTheme,
    InvalidImage,
    UnsafeContent,
    PowerBINotInstalled,
    AutomationFailed,
    ManualInterventionRequired,
    ValidationFailed,
    UnauthorizedModification,
    Cancelled,
    OutputExists,
}

/// <summary>Excepción de dominio con código funcional y mensaje apto para el usuario (sin datos sensibles).</summary>
public sealed class BrandStudioException : Exception
{
    public ErrorCode Code { get; }

    public BrandStudioException(ErrorCode code, string message, Exception? inner = null) : base(message, inner)
    {
        Code = code;
    }
}
