namespace AlugueMe.Infrastructure.Options;

public class JwtOptions
{
    public const string SectionName = "Jwt";
    public string Issuer { get; set; } = "AlugueMe";
    public string Audience { get; set; } = "AlugueMe";
    public string Secret { get; set; } = string.Empty;
    public int ExpirationHours { get; set; } = 24;
}

public class EvolutionOptions
{
    public const string SectionName = "Evolution";
    public bool Enabled { get; set; }
    public string BaseUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string WebhookSecret { get; set; } = string.Empty;
}

public class SeedOptions
{
    public const string SectionName = "Seed";
    public bool Enabled { get; set; }
    public string DemoPassword { get; set; } = "Demo@123456";
    public string SaasAdminEmail { get; set; } = "admin@allugme.com.br";
    public string SaasAdminPassword { get; set; } = "Admin123#";
    /// <summary>
    /// Redefine as senhas das contas seed a cada inicialização. Deve ser usado somente em
    /// ambientes locais/descartáveis para manter testes reproduzíveis.
    /// </summary>
    public bool ResetPasswords { get; set; }
}

public class ThemesOptions
{
    public const string SectionName = "Themes";
    public string RootPath { get; set; } = "../../themes/official";
    public string CustomRootPath { get; set; } = "../../themes/custom";
}

public class StorageOptions
{
    public const string SectionName = "Storage";
    public string MediaPath { get; set; } = "storage/media";
    public string PublicBaseUrl { get; set; } = "/media";
    /// <summary>Overrides de e-mail por tenant: {EmailTemplatesPath}/{tenantId}/{template}.html</summary>
    public string EmailTemplatesPath { get; set; } = "storage/email-templates";
}

/// <summary>URLs públicas usadas em links de e-mail (reset de senha, convites).</summary>
public class AppPublicOptions
{
    public const string SectionName = "App";
    /// <summary>Base canônica do painel, sem barra final — ex.: https://app.allugme.online</summary>
    public string DashboardBaseUrl { get; set; } = "https://app.allugme.online";
    /// <summary>Caixa que recebe as mensagens do formulário público de contato.</summary>
    public string ContactInbox { get; set; } = "contato@allugme.com.br";
}

public class RedisOptions
{
    public const string SectionName = "Redis";
    public string KeyPrefix { get; set; } = "alugueme:";
}

/// <summary>Chave Pix estática usada para receber os pagamentos de assinatura (sem gateway/PSP).</summary>
public class PixOptions
{
    public const string SectionName = "Pix";
    /// <summary>Chave Pix no formato aceito pelo Bacen (ex.: telefone em E.164 "+5511999999999").</summary>
    public string Key { get; set; } = string.Empty;
    public string MerchantName { get; set; } = "ALLUGME";
    public string MerchantCity { get; set; } = "SAO PAULO";
}

/// <summary>Mercado Pago — Pix dinâmico para cobrança de assinaturas. Enabled=false usa o cliente fake.</summary>
public class MercadoPagoOptions
{
    public const string SectionName = "MercadoPago";
    public bool Enabled { get; set; }
    public string AccessToken { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.mercadopago.com";
    /// <summary>Segredo configurado no painel do Mercado Pago para validar x-signature do webhook.</summary>
    public string WebhookSecret { get; set; } = string.Empty;
    /// <summary>URL pública do webhook enviada como notification_url (vazio = não envia).</summary>
    public string NotificationUrl { get; set; } = string.Empty;
    public int PaymentExpirationMinutes { get; set; } = 30;
    /// <summary>Somente modo fake: segundos até a cobrança simulada virar "approved".</summary>
    public int FakeApproveAfterSeconds { get; set; } = 45;
}

/// <summary>Configuração SMTP para envio de e-mails transacionais (opcional; se Host vazio, envio é ignorado).</summary>
public class EmailOptions
{
    public const string SectionName = "Smtp";
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string User { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public bool UseSsl { get; set; } = true;
    public string FromAddress { get; set; } = "no-reply@allugme.com.br";
    public string FromName { get; set; } = "Allugme";
}
