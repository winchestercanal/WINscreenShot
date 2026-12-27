using WINscreenShot.Core.Annotations;

namespace WINscreenShot.Core.Detection;

/// <summary>Categorias de dados sensíveis, na ordem em que aparecem no painel. Manual são as áreas que o usuário acrescentou.</summary>
public enum SensitiveKind { Email, Phone, Document, PostalCode, Address, Card, PixKey, IpAddress, MacAddress, ProductKey, Secret, UserName, Custom, Manual }

/// <summary>Um dado encontrado. Guarda só a posição, nunca o conteúdo.</summary>
/// <param name="Bounds">Na mesma escala do resultado do OCR.</param>
/// <param name="Line">Linha do resultado do OCR.</param>
/// <param name="Start">Início dentro do texto da linha.</param>
public sealed record Detection(SensitiveKind Kind, RectD Bounds, int Line, int Start, int Length);
