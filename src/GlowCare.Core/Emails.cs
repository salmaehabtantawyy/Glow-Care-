namespace GlowCare.Core;

public static class Emails
{
    public static OutboxEmail Verification(Account a, string link, DateTimeOffset now) => a.Language == "ar"
        ? New(a, "تأكيد بريدك الإلكتروني في GlowCare", $"مرحباً {a.Name}،\n\nافتح الرابط التالي لتأكيد بريدك الإلكتروني:\n{link}", now)
        : New(a, "Verify your GlowCare email", $"Hello {a.Name},\n\nOpen this link to verify your email address:\n{link}", now);

    public static OutboxEmail Approved(Account a, DateTimeOffset now) => a.Language == "ar"
        ? New(a, "تمت الموافقة على تسجيلك في GlowCare", $"مرحباً {a.Name}،\n\nتمت الموافقة على تسجيلك وأصبح حسابك مفعلاً.", now)
        : New(a, "Your GlowCare registration was approved", $"Hello {a.Name},\n\nYour registration was approved and your account is now active.", now);

    public static OutboxEmail Rejected(Account a, string reason, DateTimeOffset now) => a.Language == "ar"
        ? New(a, "تم رفض تسجيلك في GlowCare", $"مرحباً {a.Name}،\n\nتم رفض تسجيلك للسبب التالي:\n{reason}", now)
        : New(a, "Your GlowCare registration was rejected", $"Hello {a.Name},\n\nYour registration was rejected for this reason:\n{reason}", now);

    private static OutboxEmail New(Account a, string subject, string body, DateTimeOffset now) =>
        new() { To = a.Email, Subject = subject, Body = body, CreatedAt = now, NextAttemptAt = now };
}
