# Online multiplayer: how to get it working

## What was wrong

The online rooms code itself works. A full 2-player match through the relay (create room, join by code, play,
kill, repair, win, play again, leave) passed on this PC with 0 errors.

The problem was the server side. The relay (`Build/Relay`) only opened itself to the internet when it had a
domain name **and** a TLS certificate file. Without them it only listened on `127.0.0.1` (this PC), so friends
on other networks could never reach it.

**Fix (done):** the relay now has a plain mode, `ABYSS_PLAIN=1`. It runs on any server and players type the
server's **IP address** (for example `203.0.113.10:7780`). Traffic in plain mode is not encrypted, which is fine
for playing with friends. The secure mode (domain + certificate) still works and is described at the end.

> **Rebuild the game first.** Your current `Build/Windows` was made before this fix and would still try TLS for an
> IP address. In Unity: **Into The Abyss → Build Windows** (or File → Build Profiles → Build). Give every player
> the new build.

---

## Option 0: no server at all (simplest, free)

If you only play with a few friends, you can skip renting a server:

1. Everyone installs **Tailscale** (tailscale.com, free for personal use) and signs in to the same tailnet
   (the host invites the others), or everyone joins the same **Radmin VPN** network.
2. The host opens the game: **Multiplayer → Host game** (the normal LAN mode).
3. The others choose **Join by address** and type the host's Tailscale IP (starts with `100.`, shown in the
   Tailscale app).

This works because the VPN makes everyone look like they are on the same home network. The host's PC must
allow the game through the Windows firewall.

---

## Option A: rent a small server and run the relay (recommended for "real" online)

The relay is tiny: 1 CPU and 512 MB–1 GB RAM is plenty for many rooms of 4 players.

### 1. Get a server (Ubuntu 24.04 Linux)

Any one of these works. Prices change, so check the provider's page before you buy:

| Provider | Cheapest plan (checked December 2026) | Notes |
| --- | --- | --- |
| Oracle Cloud Free Tier | Free: two small AMD VMs (1/8 CPU, 1 GB) or a small Arm VM | Needs a card for sign-up; extra firewall step (below) |
| DigitalOcean | from about $4 per month | Simple to use |
| Hetzner Cloud | CX23 about €5.49 per month (stock varies) | Pick a location close to your players |

Choose **Ubuntu 24.04**, the smallest size, and a region near your players. When it is ready, write down its
**public IPv4 address**.

### 2. Open port 7780

- In the provider's website, find **Firewall** / **Security list** / **Networking** and add an inbound rule:
  **TCP, port 7780, from anywhere (0.0.0.0/0)**.
- **Oracle only:** Oracle's Ubuntu images also block ports inside the server. After step 3, run:
  `sudo iptables -I INPUT -p tcp --dport 7780 -j ACCEPT` and then `sudo netfilter-persistent save`.

### 3. Connect to the server

On your PC, open PowerShell and type (replace the IP):

```
ssh root@203.0.113.10
```

(On Oracle the user is `ubuntu` instead of `root`.)

### 4. Install .NET 10 on the server

```
sudo apt update && sudo apt install -y libicu74 curl
curl -sSL https://dot.net/v1/dotnet-install.sh -o dotnet-install.sh
sudo bash dotnet-install.sh --runtime dotnet --channel 10.0 --install-dir /usr/share/dotnet
sudo ln -sf /usr/share/dotnet/dotnet /usr/bin/dotnet
dotnet --list-runtimes
```

The last line should show `Microsoft.NETCore.App 10.0...`.

### 5. Copy the relay to the server

On **your PC** (a new PowerShell window, in the project folder), copy the published relay:

```
scp -r "D:\Unity\Into The Abyss\Build\Relay" root@203.0.113.10:/opt/abyss-relay
```

### 6. Make it start by itself (and restart after a crash or reboot)

Back on the server:

```
sudo tee /etc/systemd/system/abyss-relay.service > /dev/null <<'EOF'
[Unit]
Description=Into The Abyss relay
After=network-online.target

[Service]
WorkingDirectory=/opt/abyss-relay
ExecStart=/usr/bin/dotnet /opt/abyss-relay/AbyssRelay.dll
Environment=ABYSS_PLAIN=1
Environment=ABYSS_PORT=7780
Restart=always

[Install]
WantedBy=multi-user.target
EOF
sudo systemctl daemon-reload
sudo systemctl enable --now abyss-relay
sudo journalctl -u abyss-relay -n 5
```

The log should say: `listening on 0.0.0.0:7780 (plain, no encryption: players enter the IP address)`.

### 7. Play

1. Everyone opens the **new** build → **Multiplayer → Online Rooms**.
2. In **Relay server** type `203.0.113.10:7780` (your server's IP). The game remembers it.
3. The host presses **Create Room**. The lobby shows a 10-character code; send it to your friends privately.
4. The others type the code and press **Join**, then **Ready**. The host presses **Start**.

### What you replace

| Where | Replace with |
| --- | --- |
| `203.0.113.10` in the commands above | your server's public IP |
| **Relay server** box in the game | `YOUR.SERVER.IP:7780` |
| `ABYSS_PORT=7780` (optional) | another port, if you change it open that port instead and type it after the IP |

Nothing in the Unity project has to be edited for the address: players type it in the menu.

To make it the default for everyone, you can put it in `Assets/Scripts/UI/MainMenu.cs`: in
`PlayerPrefs.GetString("ita.relay","")` change `""` to `"YOUR.SERVER.IP:7780"`, then rebuild.

### Useful commands on the server

- See if it runs: `sudo systemctl status abyss-relay`
- Live log: `sudo journalctl -u abyss-relay -f`
- Restart after copying a new relay: `sudo systemctl restart abyss-relay`

---

## Option B: secure mode (domain + certificate), optional

Use this if you want the traffic encrypted. Players then type a **name** (like `abyss.duckdns.org`) instead of an IP.

1. Get a free name at **duckdns.org** and point it at your server's IP.
2. Open port 80 for a moment and get a certificate on the server:
   `sudo apt install -y certbot` then `sudo certbot certonly --standalone -d abyss.duckdns.org`
3. Turn it into a PFX file:
   `sudo openssl pkcs12 -export -out /opt/abyss-relay/relay.pfx -inkey /etc/letsencrypt/live/abyss.duckdns.org/privkey.pem -in /etc/letsencrypt/live/abyss.duckdns.org/fullchain.pem -passout pass:CHOOSE_A_PASSWORD`
4. In the service file replace `Environment=ABYSS_PLAIN=1` with
   `Environment=ABYSS_PFX=/opt/abyss-relay/relay.pfx` and `Environment=ABYSS_PFX_PASSWORD=CHOOSE_A_PASSWORD`,
   then `sudo systemctl daemon-reload && sudo systemctl restart abyss-relay`. The log should say `TLS`.
5. Players type `abyss.duckdns.org:7780`.

Let's Encrypt certificates last 90 days; after certbot renews it, repeat step 3 and restart the relay.
Never put the PFX file or its password in the game, the build or a GitHub repository.

---

## Testing on one PC

```
$env:ABYSS_PORT="7780"; dotnet "D:\Unity\Into The Abyss\Build\Relay\AbyssRelay.dll"
```

Start the game twice, Online Rooms, relay `127.0.0.1`, Create Room in one, join with the code in the other.
