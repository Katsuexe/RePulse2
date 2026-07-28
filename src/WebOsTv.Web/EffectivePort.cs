namespace WebOsTv.Web
{
    /// <summary>
    /// Encapsule le port HTTP effectivement utilisé par Kestrel au démarrage.
    /// Injecté comme singleton pour que les endpoints /api/settings/port puissent
    /// le lire sans capturer de variable locale de Program.cs.
    /// </summary>
    public sealed record EffectivePort(int Value);
}
