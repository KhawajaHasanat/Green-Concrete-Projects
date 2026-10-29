namespace CRM.Web.Modules.Telephony;

public class TelephonySettings
{
    public bool Enabled { get; set; } = true;
    public string Provider { get; set; } = "ExacallWebRTC";
    public string WebRtcUrl { get; set; } = "https://phonex5.exacall.com/webrtc/";
    public string Username { get; set; } = "40791007";
    public string Extension { get; set; } = "1007";
    public string Password { get; set; } = "Aq9A{o`32Dfb\\8y";
    public bool AutoDial { get; set; } = true;
}
