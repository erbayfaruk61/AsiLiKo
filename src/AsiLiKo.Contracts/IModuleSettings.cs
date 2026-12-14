namespace AsiLiKo.Contracts;

/// <summary>
/// Bir modülün kalıcı ayar şeması için temel kontrakt.
/// </summary>
public interface IModuleSettings
{
    string ModuleId { get; }
    bool IsEnabled { get; set; }
}
