namespace DevInstance.DevCoreApp.Server.EmailProcessor.Ses.Core;

/// <summary>
/// Settings for <see cref="SesEmailProvider"/>, read from the <c>EmailConfiguration</c> section.
/// Credentials are deliberately absent: the AWS SDK resolves them from its default chain
/// (EC2/ECS role, environment variables, shared profile).
/// </summary>
public class SesEmailOptions
{
    /// <summary>
    /// AWS region of the SES account (identities and sending quota are per region), e.g.
    /// <c>us-east-1</c>. Empty = the SDK's own lookup (<c>AWS_REGION</c>, profile, instance metadata).
    /// </summary>
    public string? Region { get; set; }

    /// <summary>
    /// Optional SES configuration set applied to every message (event publishing to
    /// CloudWatch/SNS, dedicated IP pools, reputation metrics). Empty = account default.
    /// </summary>
    public string? ConfigurationSetName { get; set; }

    /// <summary>
    /// Optional endpoint override for SES-compatible emulators (e.g. LocalStack at
    /// <c>http://localhost:4566</c>). Empty = the regional AWS endpoint.
    /// </summary>
    public string? ServiceUrl { get; set; }
}
