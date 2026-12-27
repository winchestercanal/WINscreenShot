using WINscreenShot.App.Resources;
using WINscreenShot.Core.Detection;

namespace WINscreenShot.App.Sensitive;

public static class SensitiveNames
{
    public static string Of(SensitiveKind kind) => kind switch
    {
        SensitiveKind.Email => Texts.KindEmail,
        SensitiveKind.Phone => Texts.KindPhone,
        SensitiveKind.Document => Texts.KindDocument,
        SensitiveKind.PostalCode => Texts.KindPostalCode,
        SensitiveKind.Address => Texts.KindAddress,
        SensitiveKind.Card => Texts.KindCard,
        SensitiveKind.PixKey => Texts.KindPixKey,
        SensitiveKind.IpAddress => Texts.KindIpAddress,
        SensitiveKind.MacAddress => Texts.KindMacAddress,
        SensitiveKind.ProductKey => Texts.KindProductKey,
        SensitiveKind.Secret => Texts.KindSecret,
        SensitiveKind.UserName => Texts.KindUserName,
        SensitiveKind.Custom => Texts.KindCustom,
        _ => Texts.KindManual,
    };
}
