namespace WebOsTv.Web
{
    // Records de désérialisation des corps JSON reçus par les endpoints de Program.cs.
    // Regroupés ici dans un namespace nommé (requis par S3903 / Sonar).

    record ConnectRequest(string Host, bool Secure);
    record ButtonRequest(string Name);
    record TypeRequest(string Text);
    record VolumeRequest(int Value);
    record MuteRequest(bool Value);
    record NotifyRequest(string Message);
    record LaunchRequest(string AppId);
    record MoveRequest(double Dx, double Dy, int Drag = 0);
    record DeleteRequest(int Count = 1);
    record ScrollRequest(double Dx, double Dy);
    record KeyBindingRequest(string Key, string Action);

    // Valeur attendue : nombre à virgule brut envoyé par le curseur de réglage
    // (déjà snappé au pas côté client, re-arrondi/borné côté serveur avant écriture,
    // cf. AppDatabase.ClampSensitivity).
    record SensitivityRequest(double Value);
    record ScrollInvertRequest(bool Value);
    record ThemeRequest(string Value);
    record PortRequest(int Port);
    record PingIntervalRequest(double Value);
}
