import socket, json
IP, PORT = "192.168.1.50", 30000
s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
s.bind(("0.0.0.0", PORT))
s.settimeout(3)
for method, params in [("Marstek.GetDevice", {"ble_mac": "0"}),
                       ("ES.GetStatus", {"id": 0}),
                       ("Bat.GetStatus", {"id": 0}),
                       ("EM.GetStatus", {"id": 0}),
                       ("Wifi.GetStatus", {"id": 0})]:
    for attempt in range(3):
        s.sendto(json.dumps({"id": 1, "method": method, "params": params}).encode(), (IP, PORT))
        try:
            print(method, s.recvfrom(4096)[0].decode())
            break
        except socket.timeout:
            print(method, "no reply, attempt", attempt + 1)
