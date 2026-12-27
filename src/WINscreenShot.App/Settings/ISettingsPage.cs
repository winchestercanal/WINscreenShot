using WINscreenShot.Core.Settings;

namespace WINscreenShot.App.Settings;

/// <summary>Uma página da janela de configurações. Nada muda até o usuário salvar.</summary>
public interface ISettingsPage
{
    string Title { get; }
    /// <summary>Símbolo da fonte Segoe Fluent Icons.</summary>
    string Icon { get; }
    /// <summary>Confere o que foi digitado e mostra o problema na própria página.</summary>
    bool Validate() => true;
    AppSettings Apply(AppSettings settings) => settings;
    /// <summary>O que não fica no arquivo de configurações.</summary>
    void Commit() { }
}
