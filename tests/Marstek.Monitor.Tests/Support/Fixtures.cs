namespace Marstek.Monitor.Tests.Support;

/// <summary>Real station results recorded on 2026-12-23 (addresses replaced), see docs/samples.</summary>
public static class Fixtures
{
    public const string Device = """{"device":"VenusE 3.0","ver":151,"ble_mac":"000000000000","wifi_mac":"000000000000","wifi_name":"home","ip":"192.168.1.50"}""";
    public const string Es = """{"id":0,"bat_soc":74,"bat_cap":5120,"pv_power":0,"ongrid_power":0,"offgrid_power":144,"total_pv_energy":0,"total_grid_output_energy":3730,"total_grid_input_energy":94867,"total_load_energy":0}""";
    public const string Bat = """{"id":0,"soc":74,"charg_flag":true,"dischrg_flag":true,"bat_temp":31.0,"bat_capacity":3793.0,"rated_capacity":5120.0}""";
    public const string Wifi = """{"id":0,"wifi_mac":"000000000000","ssid":"home","rssi":-65,"sta_ip":"192.168.1.50"}""";

    public static string Reply(int id, string method) => "{\"id\":" + id + ",\"src\":\"VNSE3-0-000000000000\",\"result\":" + ResultFor(method) + "}";

    public static string Error(int id, int code) => "{\"id\":" + id + ",\"error\":{\"code\":" + code + ",\"message\":\"err\"}}";

    public static string ResultFor(string method) => method switch
    {
        "Marstek.GetDevice" => Device,
        "ES.GetStatus" => Es,
        "Bat.GetStatus" => Bat,
        "Wifi.GetStatus" => Wifi,
        _ => "{}",
    };
}
