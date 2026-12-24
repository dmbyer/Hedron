namespace Hedron.Server.Sessions
{
    /// <summary>Where the telnet listener binds (configuration section <c>Server</c>).</summary>
    internal sealed class TelnetOptions
    {
        public const string SectionName = "Server";

        public int Port { get; set; } = 4000;
        public string BindAddress { get; set; } = "0.0.0.0";
    }
}
