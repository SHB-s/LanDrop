package com.landrop.lan;

import android.util.Log;

import org.json.JSONObject;

import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.InterfaceAddress;
import java.net.NetworkInterface;
import java.nio.charset.StandardCharsets;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.Map;

/**
 * 自动发现电脑端：电脑每 2.5 秒广播一次，这里一边监听一边也可以主动询问。
 * 手机开热点、电脑作为客户端连过来时，靠的就是电脑的广播。
 */
public final class ServerFinder {
    private static final String TAG = "LanDropFinder";
    public static final int PORT = 8849;
    private static final String PROBE = "LANDROP_DISCOVER_V1";

    public static final class Server {
        public final String name;
        public final String host;
        public final int port;
        public final boolean auth;

        Server(String name, String host, int port, boolean auth) {
            this.name = name;
            this.host = host;
            this.port = port;
            this.auth = auth;
        }

        public String label() {
            return name + "  " + host + ":" + port;
        }
    }

    public interface Listener {
        void onServer(Server server);
    }

    private final Map<String, Server> found = new LinkedHashMap<>();
    private DatagramSocket socket;
    private Thread thread;
    private volatile boolean running;
    private Listener listener;

    public void start(Listener listener) {
        if (running) {
            this.listener = listener;
            return;
        }
        this.listener = listener;
        try {
            socket = new DatagramSocket(null);
            socket.setReuseAddress(true);
            socket.bind(new InetSocketAddress(PORT));
            socket.setBroadcast(true);
            socket.setSoTimeout(1000);
        } catch (Exception e) {
            Log.w(TAG, "无法监听发现端口: " + e.getMessage());
            socket = null;
            return;
        }
        running = true;
        thread = new Thread(new Runnable() {
            @Override
            public void run() {
                receiveLoop();
            }
        }, "LanDropDiscovery");
        thread.setDaemon(true);
        thread.start();
    }

    public void stop() {
        running = false;
        if (socket != null) {
            try {
                socket.close();
            } catch (Exception ignored) {
            }
            socket = null;
        }
    }

    /** 重新扫描前清空已发现的列表，让同一个电脑可以再次出现在结果里。 */
    public void clear() {
        found.clear();
    }

    /** 主动广播一次询问，电脑收到后会立刻回应。 */
    public void probe() {
        final DatagramSocket current = socket;
        if (current == null) return;
        new Thread(new Runnable() {
            @Override
            public void run() {
                byte[] data = PROBE.getBytes(StandardCharsets.UTF_8);
                try {
                    current.send(new DatagramPacket(data, data.length,
                            InetAddress.getByName("255.255.255.255"), PORT));
                } catch (Exception ignored) {
                }
                try {
                    for (NetworkInterface nic : Collections.list(NetworkInterface.getNetworkInterfaces())) {
                        if (!nic.isUp() || nic.isLoopback()) continue;
                        for (InterfaceAddress address : nic.getInterfaceAddresses()) {
                            InetAddress broadcast = address.getBroadcast();
                            if (broadcast == null) continue;
                            try {
                                current.send(new DatagramPacket(data, data.length, broadcast, PORT));
                            } catch (Exception ignored) {
                            }
                        }
                    }
                } catch (Exception ignored) {
                }
            }
        }, "LanDropProbe").start();
    }

    private void receiveLoop() {
        byte[] buffer = new byte[4096];
        while (running) {
            DatagramSocket current = socket;
            if (current == null) break;
            try {
                DatagramPacket packet = new DatagramPacket(buffer, buffer.length);
                current.receive(packet);
                String text = new String(packet.getData(), 0, packet.getLength(), StandardCharsets.UTF_8);
                handlePacket(text, packet.getAddress());
            } catch (java.net.SocketTimeoutException e) {
                // 正常，继续等
            } catch (Exception e) {
                if (!running) break;
                try {
                    Thread.sleep(200);
                } catch (InterruptedException ignored) {
                }
            }
        }
    }

    private void handlePacket(String text, InetAddress source) {
        if (!text.startsWith("{")) return;
        try {
            JSONObject json = new JSONObject(text);
            if (!"LanDrop".equals(json.optString("app"))) return;
            String host = source.getHostAddress();
            int port = json.optInt("port", 8848);
            String key = host + ":" + port;
            if (found.containsKey(key)) return;
            Server server = new Server(json.optString("name", "电脑"), host, port, json.optBoolean("auth", false));
            found.put(key, server);
            Listener current = listener;
            if (current != null) current.onServer(server);
        } catch (Exception ignored) {
        }
    }
}