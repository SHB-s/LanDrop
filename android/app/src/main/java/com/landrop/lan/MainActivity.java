package com.landrop.lan;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ContentResolver;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.database.Cursor;
import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.provider.OpenableColumns;
import android.text.TextUtils;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.view.Window;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.view.WindowManager;
import android.widget.AbsListView;
import android.widget.BaseAdapter;
import android.widget.Button;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.HorizontalScrollView;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.ProgressBar;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;

import org.json.JSONObject;

import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/** 手机端主界面：发现电脑 → 浏览共享文件夹 → 下载 / 上传。 */
public class MainActivity extends Activity {
    private static final int REQUEST_PICK_FILES = 1001;

    private final Handler ui = new Handler(Looper.getMainLooper());
    private final ExecutorService pool = Executors.newCachedThreadPool();
    private final ExecutorService transferPool = Executors.newSingleThreadExecutor();

    private SharedPreferences prefs;
    private ServerFinder finder;

    private String host = "";
    private int port = 8848;
    private String authCode = "";
    private String serverName = "";
    private String currentPath = "";
    private boolean connected = false;
    private boolean transferBusy = false;
    private int foundCount = 0;

    private final List<FileItem> items = new ArrayList<>();
    private FileAdapter adapter;

    private LinearLayout header;
    private FrameLayout content;
    private LinearLayout connectView;
    private LinearLayout browseView;

    private EditText ipInput;
    private EditText codeInput;
    private TextView connectButton;
    private TextView scanButton;
    private TextView scanStatus;
    private LinearLayout discoveredList;

    private TextView headerStatus;
    private TextView connName;
    private TextView connAddr;
    private TextView pathLabel;
    private TextView emptyLabel;
    private TextView upButton;
    private TextView refreshButton;
    private ProgressBar loading;
    private ListView listView;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        try {
            setup();
        } catch (Throwable error) {
            // 任何启动期异常都不要直接闪退：把错误显示在屏幕上，同时写进文件
            String where = CrashHandler.save(this, "启动失败", error);
            showFatalError(error, where);
        }
    }

    private void setup() {
        prefs = getSharedPreferences("landrop", MODE_PRIVATE);
        finder = new ServerFinder();

        try {
            Window window = getWindow();
            window.setDecorFitsSystemWindows(false);
            window.setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
            WindowInsetsController controller = window.getInsetsController();
            if (controller != null) {
                controller.setSystemBarsAppearance(WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS,
                        WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS);
            }
        } catch (Throwable ignored) {
            // 个别系统上系统栏相关 API 可能不可用，不影响主要功能
        }

        buildUi();
        restoreSettings();
        startDiscovery();

        try {
            getOnBackInvokedDispatcher().registerOnBackInvokedCallback(
                    android.window.OnBackInvokedDispatcher.PRIORITY_DEFAULT, this::handleBack);
        } catch (Throwable ignored) {
            // 注册失败时退回 onBackPressed
        }

        if (!host.isEmpty()) {
            connect(host, port);
        } else {
            startScan();
        }
    }

    private void showFatalError(Throwable error, String savedPath) {
        ScrollView scroll = new ScrollView(this);
        scroll.setBackgroundColor(Color.WHITE);
        LinearLayout box = UiKit.column(this);
        int pad = UiKit.dp(this, 20);
        box.setPadding(pad, pad, pad, pad);

        TextView title = UiKit.text(this, "启动失败（" + CrashHandler.VERSION + "）", 18f, Color.rgb(200, 40, 40), true);
        box.addView(title);

        TextView hint = UiKit.text(this,
                "下面的信息可以复制/截图发给我。崩溃记录已保存到："
                        + (savedPath == null || savedPath.isEmpty() ? "应用私有目录" : savedPath),
                12f, Color.DKGRAY, false);
        LinearLayout.LayoutParams hintParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        hintParams.topMargin = UiKit.dp(this, 8);
        box.addView(hint, hintParams);

        TextView detail = UiKit.text(this, CrashHandler.describe(error), 11f, Color.rgb(40, 44, 52), false);
        detail.setTextIsSelectable(true);
        LinearLayout.LayoutParams detailParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        detailParams.topMargin = UiKit.dp(this, 12);
        box.addView(detail, detailParams);

        scroll.addView(box);
        setContentView(scroll);
    }

    @Override
    @SuppressWarnings("deprecation")
    public void onBackPressed() {
        handleBack();
    }

    @Override
    protected void onDestroy() {
        super.onDestroy();
        if (finder != null) finder.stop();
        pool.shutdownNow();
        transferPool.shutdownNow();
    }

    private void handleBack() {
        if (connected && !currentPath.isEmpty()) {
            loadPath(parentOf(currentPath));
        } else {
            finish();
        }
    }

    // ------------------------------------------------------------ 界面搭建

    private void buildUi() {
        LinearLayout root = UiKit.column(this);
        root.setBackgroundColor(UiKit.BG);

        header = UiKit.column(this);
        GradientDrawable headerBackground = new GradientDrawable(
                GradientDrawable.Orientation.LEFT_RIGHT,
                new int[]{UiKit.BLUE_DARK, UiKit.BLUE});
        header.setBackground(headerBackground);
        int pad = UiKit.dp(this, 20);
        header.setPadding(pad, pad, pad, UiKit.dp(this, 18));

        LinearLayout titleRow = UiKit.row(this);
        TextView title = UiKit.text(this, "局域网快传", 22f, Color.WHITE, true);
        headerStatus = UiKit.text(this, "未连接", 12f, Color.rgb(210, 226, 255), false);
        headerStatus.setGravity(Gravity.END);
        LinearLayout.LayoutParams titleParams = new LinearLayout.LayoutParams(0,
                ViewGroup.LayoutParams.WRAP_CONTENT, 1f);
        titleRow.addView(title, titleParams);
        titleRow.addView(headerStatus);
        header.addView(titleRow);

        TextView subtitle = UiKit.text(this, "v" + CrashHandler.VERSION + " · 手机 ↔ 电脑 · 同一个 Wi-Fi 或手机热点直传", 12f,
                Color.rgb(196, 216, 255), false);
        LinearLayout.LayoutParams subtitleParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        subtitleParams.topMargin = UiKit.dp(this, 6);
        header.addView(subtitle, subtitleParams);

        content = new FrameLayout(this);

        connectView = buildConnectView();
        browseView = buildBrowseView();
        browseView.setVisibility(View.GONE);
        content.addView(connectView, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        content.addView(browseView, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));

        LinearLayout.LayoutParams contentParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f);
        root.addView(header, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        root.addView(content, contentParams);

        root.setOnApplyWindowInsetsListener((view, insets) -> {
            android.graphics.Insets bars = insets.getInsets(
                    WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
            header.setPadding(pad, bars.top + pad, pad, UiKit.dp(this, 18));
            content.setPadding(0, 0, 0, bars.bottom);
            return WindowInsets.CONSUMED;
        });

        setContentView(root);
    }

    private LinearLayout buildConnectView() {
        ScrollView scroll = new ScrollView(this);
        scroll.setFillViewport(true);
        scroll.setOverScrollMode(View.OVER_SCROLL_NEVER);

        LinearLayout column = UiKit.column(this);
        int pad = UiKit.dp(this, 14);
        column.setPadding(pad, pad, pad, pad);

        // 连接卡片
        LinearLayout card = UiKit.card(this);
        LinearLayout.LayoutParams cardParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        cardParams.bottomMargin = UiKit.dp(this, 12);

        TextView cardTitle = UiKit.text(this, "连接电脑", 17f, UiKit.INK, true);
        card.addView(cardTitle);

        TextView hint = UiKit.text(this,
                "电脑上打开「局域网快传」，手机和电脑连同一个 Wi-Fi（或电脑连手机热点），然后点「扫描局域网」。",
                13f, UiKit.MUTED, false);
        hint.setLineSpacing(0, 1.25f);
        LinearLayout.LayoutParams hintParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        hintParams.topMargin = UiKit.dp(this, 6);
        card.addView(hint, hintParams);

        LinearLayout addressRow = UiKit.row(this);
        LinearLayout.LayoutParams addressParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        addressParams.topMargin = UiKit.dp(this, 14);
        ipInput = UiKit.input(this, "电脑地址，例如 192.168.1.5:8848");
        ipInput.setSingleLine(true);
        ipInput.setInputType(android.text.InputType.TYPE_CLASS_TEXT);
        LinearLayout.LayoutParams inputParams = new LinearLayout.LayoutParams(0,
                ViewGroup.LayoutParams.WRAP_CONTENT, 1f);
        addressRow.addView(ipInput, inputParams);

        connectButton = UiKit.primaryButton(this, "连接");
        LinearLayout.LayoutParams connectParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        connectParams.leftMargin = UiKit.dp(this, 8);
        addressRow.addView(connectButton, connectParams);
        connectButton.setOnClickListener(v -> onConnectClicked());
        card.addView(addressRow, addressParams);

        codeInput = UiKit.input(this, "访问码（电脑端没设置就留空）");
        LinearLayout.LayoutParams codeParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        codeParams.topMargin = UiKit.dp(this, 8);
        card.addView(codeInput, codeParams);

        LinearLayout scanRow = UiKit.row(this);
        LinearLayout.LayoutParams scanRowParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        scanRowParams.topMargin = UiKit.dp(this, 12);
        scanButton = UiKit.softButton(this, "扫描局域网");
        scanButton.setOnClickListener(v -> startScan());
        scanRow.addView(scanButton);

        scanStatus = UiKit.text(this, "", 12f, UiKit.MUTED, false);
        LinearLayout.LayoutParams statusParams = new LinearLayout.LayoutParams(0,
                ViewGroup.LayoutParams.WRAP_CONTENT, 1f);
        statusParams.leftMargin = UiKit.dp(this, 10);
        scanRow.addView(scanStatus, statusParams);
        card.addView(scanRow, scanRowParams);

        discoveredList = UiKit.column(this);
        LinearLayout.LayoutParams foundParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        foundParams.topMargin = UiKit.dp(this, 10);
        card.addView(discoveredList, foundParams);

        column.addView(card, cardParams);

        // 说明卡片
        LinearLayout help = UiKit.card(this);
        help.addView(UiKit.text(this, "怎么用", 15f, UiKit.INK, true));
        TextView steps = UiKit.text(this,
                "1. 电脑端点「启动服务」，记下窗口里的地址。\n"
                        + "2. 手机点「扫描局域网」自动发现，或直接输入电脑地址。\n"
                        + "3. 进入共享文件夹后：点文件＝下载到手机，点文件夹＝进入，长按＝删除。\n"
                        + "4. 点「上传文件」把手机里的照片、文档传到电脑。\n\n"
                        + "传输只走局域网，不经过互联网；速度取决于路由器或热点的带宽。",
                13f, UiKit.MUTED, false);
        steps.setLineSpacing(UiKit.dp(this, 3), 1.2f);
        LinearLayout.LayoutParams stepsParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        stepsParams.topMargin = UiKit.dp(this, 8);
        help.addView(steps, stepsParams);
        column.addView(help);

        scroll.addView(column);
        LinearLayout wrapper = UiKit.column(this);
        wrapper.addView(scroll, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        return wrapper;
    }

    private LinearLayout buildBrowseView() {
        LinearLayout column = UiKit.column(this);
        int pad = UiKit.dp(this, 12);
        column.setPadding(pad, pad, pad, pad);

        // 当前连接
        LinearLayout strip = UiKit.card(this);
        strip.setPadding(UiKit.dp(this, 14), UiKit.dp(this, 10), UiKit.dp(this, 14), UiKit.dp(this, 10));
        LinearLayout stripRow = UiKit.row(this);
        LinearLayout nameColumn = UiKit.column(this);
        connName = UiKit.text(this, "电脑", 15f, UiKit.INK, true);
        connAddr = UiKit.text(this, "", 12f, UiKit.MUTED, false);
        nameColumn.addView(connName);
        nameColumn.addView(connAddr);
        stripRow.addView(nameColumn, new LinearLayout.LayoutParams(0,
                ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
        TextView disconnect = UiKit.softButton(this, "断开");
        disconnect.setOnClickListener(v -> disconnect());
        stripRow.addView(disconnect);
        strip.addView(stripRow);
        column.addView(strip);

        // 操作按钮
        HorizontalScrollView toolbarScroll = new HorizontalScrollView(this);
        toolbarScroll.setHorizontalScrollBarEnabled(false);
        LinearLayout toolbar = UiKit.row(this);
        LinearLayout.LayoutParams toolbarParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        toolbarParams.topMargin = UiKit.dp(this, 10);

        TextView uploadButton = UiKit.primaryButton(this, "上传文件");
        uploadButton.setOnClickListener(v -> pickFiles());
        toolbar.addView(uploadButton);
        TextView mkdirButton = UiKit.softButton(this, "新建文件夹");
        LinearLayout.LayoutParams mkdirParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        mkdirParams.leftMargin = UiKit.dp(this, 8);
        mkdirButton.setOnClickListener(v -> showMkdirDialog());
        toolbar.addView(mkdirButton, mkdirParams);

        upButton = UiKit.softButton(this, "上一级");
        LinearLayout.LayoutParams upParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        upParams.leftMargin = UiKit.dp(this, 8);
        upButton.setOnClickListener(v -> {
            if (!currentPath.isEmpty()) loadPath(parentOf(currentPath));
        });
        toolbar.addView(upButton, upParams);

        refreshButton = UiKit.softButton(this, "刷新");
        LinearLayout.LayoutParams refreshParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        refreshParams.leftMargin = UiKit.dp(this, 8);
        refreshButton.setOnClickListener(v -> loadPath(currentPath));
        toolbar.addView(refreshButton, refreshParams);

        toolbarScroll.addView(toolbar);
        column.addView(toolbarScroll, toolbarParams);

        pathLabel = UiKit.text(this, "共享文件夹", 13f, UiKit.MUTED, false);
        pathLabel.setSingleLine(true);
        pathLabel.setEllipsize(TextUtils.TruncateAt.START);
        LinearLayout.LayoutParams pathParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        pathParams.topMargin = UiKit.dp(this, 10);
        pathParams.leftMargin = UiKit.dp(this, 4);
        column.addView(pathLabel, pathParams);

        // 文件列表
        FrameLayout listCard = new FrameLayout(this);
        GradientDrawable cardBackground = UiKit.rounded(this, UiKit.WHITE, 16f);
        listCard.setBackground(cardBackground);
        listCard.setElevation(UiKit.dp(this, 2));
        listCard.setClipToOutline(true);
        LinearLayout.LayoutParams listParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f);
        listParams.topMargin = UiKit.dp(this, 8);

        listView = new ListView(this);
        listView.setDivider(new android.graphics.drawable.ColorDrawable(UiKit.LINE));
        listView.setDividerHeight(1);
        listView.setBackgroundColor(UiKit.WHITE);
        listView.setCacheColorHint(Color.TRANSPARENT);
        listView.setVerticalScrollBarEnabled(true);
        adapter = new FileAdapter();
        listView.setAdapter(adapter);
        listCard.addView(listView, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));

        emptyLabel = UiKit.text(this, "这个文件夹是空的", 14f, UiKit.MUTED, false);
        emptyLabel.setGravity(Gravity.CENTER);
        emptyLabel.setVisibility(View.GONE);
        listCard.addView(emptyLabel, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT,
                Gravity.CENTER));

        loading = new ProgressBar(this);
        loading.setVisibility(View.GONE);
        listCard.addView(loading, new FrameLayout.LayoutParams(
                UiKit.dp(this, 36), UiKit.dp(this, 36), Gravity.CENTER));

        column.addView(listCard, listParams);

        TextView bottomHint = UiKit.text(this,
                "点文件下载到手机 · 点文件夹进入 · 长按可删除或下载", 11f, UiKit.MUTED, false);
        bottomHint.setGravity(Gravity.CENTER);
        LinearLayout.LayoutParams bottomParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        bottomParams.topMargin = UiKit.dp(this, 8);
        column.addView(bottomHint, bottomParams);

        listView.setOnItemClickListener((parent, view, position, id) -> {
            FileItem item = items.get(position);
            if (item.dir) {
                loadPath(joinPath(currentPath, item.name));
            } else {
                downloadItem(item);
            }
        });
        listView.setOnItemLongClickListener((parent, view, position, id) -> {
            showItemMenu(items.get(position));
            return true;
        });

        return column;
    }

    // ------------------------------------------------------------ 设置与发现

    private void restoreSettings() {
        host = prefs.getString("host", "");
        port = prefs.getInt("port", 8848);
        authCode = prefs.getString("code", "");
        serverName = prefs.getString("name", "");
        codeInput.setText(authCode);
        if (!host.isEmpty()) {
            ipInput.setText(port == 8848 ? host : host + ":" + port);
        }
    }

    private void startDiscovery() {
        finder.start(server -> ui.post(() -> onServerFound(server)));
    }

    private void startScan() {
        if (connected) return;
        foundCount = 0;
        finder.clear();
        discoveredList.removeAllViews();
        scanStatus.setText("正在扫描…");
        startDiscovery();
        finder.probe();
        ui.postDelayed(() -> finder.probe(), 700);
        ui.postDelayed(() -> {
            if (!connected) {
                scanStatus.setText(foundCount == 0
                        ? "没找到电脑：确认电脑端已启动服务、在同一网络、防火墙已放行"
                        : "找到 " + foundCount + " 台电脑");
            }
        }, 3000);
    }

    private void onServerFound(ServerFinder.Server server) {
        if (connected) return;
        foundCount++;
        scanStatus.setText("找到 " + foundCount + " 台电脑，点下面直接连接");

        TextView row = UiKit.text(this, "💻  " + server.name + "\n      " + server.host + ":" + server.port,
                14f, UiKit.INK, false);
        row.setGravity(Gravity.CENTER_VERTICAL);
        row.setBackground(new android.graphics.drawable.RippleDrawable(
                android.content.res.ColorStateList.valueOf(0x22000000),
                UiKit.roundedWithStroke(this, UiKit.SOFT, 12f, UiKit.LINE), null));
        int padH = UiKit.dp(this, 14);
        int padV = UiKit.dp(this, 10);
        row.setPadding(padH, padV, padH, padV);
        row.setLineSpacing(0, 1.15f);
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        params.topMargin = UiKit.dp(this, 8);
        row.setOnClickListener(v -> {
            ipInput.setText(server.host + ":" + server.port);
            authCode = codeInput.getText().toString().trim();
            connect(server.host, server.port);
        });
        discoveredList.addView(row, params);
    }

    private void onConnectClicked() {
        String raw = ipInput.getText().toString().trim();
        if (raw.isEmpty()) {
            toast("先输入电脑地址，或点「扫描局域网」");
            return;
        }
        String targetHost = raw;
        int targetPort = 8848;
        int colon = raw.lastIndexOf(':');
        if (colon > 0 && colon < raw.length() - 1) {
            targetHost = raw.substring(0, colon).trim();
            try {
                targetPort = Integer.parseInt(raw.substring(colon + 1).trim());
            } catch (NumberFormatException ignored) {
                targetPort = 8848;
            }
        }
        authCode = codeInput.getText().toString().trim();
        connect(targetHost, targetPort);
    }

    private void connect(final String targetHost, final int targetPort) {
        final String code = codeInput.getText().toString().trim();
        scanStatus.setText("正在连接 " + targetHost + " …");
        connectButton.setText("连接中…");
        connectButton.setEnabled(false);
        pool.execute(() -> {
            try {
                JSONObject info = LanApi.info(targetHost, targetPort, code);
                ui.post(() -> onConnected(targetHost, targetPort, code, info));
            } catch (LanApi.ApiException e) {
                ui.post(() -> onConnectFailed(targetHost, e));
            } catch (Exception e) {
                ui.post(() -> onConnectFailed(targetHost, e));
            }
        });
    }

    private void onConnected(String targetHost, int targetPort, String code, JSONObject info) {
        host = targetHost;
        port = targetPort;
        authCode = code;
        serverName = info.optString("name", targetHost);
        connected = true;
        transferBusy = false;
        connectButton.setText("连接");
        connectButton.setEnabled(true);

        prefs.edit()
                .putString("host", host)
                .putInt("port", port)
                .putString("code", authCode)
                .putString("name", serverName)
                .apply();

        headerStatus.setText("已连接 · " + serverName);
        connName.setText(serverName);
        connAddr.setText(host + ":" + port + "  ·  " + info.optString("root", ""));
        connectView.setVisibility(View.GONE);
        browseView.setVisibility(View.VISIBLE);
        currentPath = "";
        loadPath("");
        toast("已连接到 " + serverName);
    }

    private void onConnectFailed(String targetHost, Exception error) {
        connectButton.setText("连接");
        connectButton.setEnabled(true);
        String message;
        if (error instanceof LanApi.ApiException && ((LanApi.ApiException) error).status == 403) {
            message = "需要访问码：请在电脑端窗口查看并填入下方访问码";
        } else {
            message = "连不上 " + targetHost + "：" + safeMessage(error);
        }
        scanStatus.setText(message);
        toast(message);
    }

    private void disconnect() {
        connected = false;
        items.clear();
        adapter.notifyDataSetChanged();
        browseView.setVisibility(View.GONE);
        connectView.setVisibility(View.VISIBLE);
        headerStatus.setText("未连接");
        currentPath = "";
        connectButton.setText("连接");
        connectButton.setEnabled(true);
        prefs.edit().remove("host").apply();
        startScan();
    }

    // ------------------------------------------------------------ 浏览

    private void loadPath(final String path) {
        if (!connected) return;
        final String target = path == null ? "" : path;
        loading.setVisibility(View.VISIBLE);
        emptyLabel.setVisibility(View.GONE);
        pool.execute(() -> {
            try {
                JSONObject response = LanApi.list(host, port, authCode, target);
                final List<FileItem> parsed = FileItem.parseList(response);
                ui.post(() -> {
                    currentPath = target;
                    items.clear();
                    items.addAll(parsed);
                    adapter.notifyDataSetChanged();
                    loading.setVisibility(View.GONE);
                    emptyLabel.setVisibility(items.isEmpty() ? View.VISIBLE : View.GONE);
                    updatePathLabel();
                });
            } catch (Exception e) {
                ui.post(() -> {
                    loading.setVisibility(View.GONE);
                    emptyLabel.setVisibility(items.isEmpty() ? View.VISIBLE : View.GONE);
                    toast("读取文件夹失败：" + safeMessage(e));
                });
            }
        });
    }

    private void updatePathLabel() {
        String text = "共享文件夹";
        if (!currentPath.isEmpty()) {
            text = "共享文件夹 / " + currentPath.replace("/", " / ");
        }
        pathLabel.setText(text);
        upButton.setAlpha(currentPath.isEmpty() ? 0.45f : 1f);
        upButton.setEnabled(!currentPath.isEmpty());
    }

    // ------------------------------------------------------------ 下载

    private void downloadItem(final FileItem item) {
        if (transferBusy) {
            toast("正在传输，请等这次完成");
            return;
        }
        final String remotePath = joinPath(currentPath, item.name);
        final ContentResolver resolver = getContentResolver();
        final String displayName = Downloader.uniqueName(resolver, item.name);
        Uri target;
        try {
            target = Downloader.createPending(resolver, displayName, Downloader.mimeOf(displayName));
        } catch (Exception e) {
            toast("创建下载文件失败：" + safeMessage(e));
            return;
        }
        if (target == null) {
            toast("创建下载文件失败");
            return;
        }

        final Uri uri = target;
        final CancelTokenHolder holder = new CancelTokenHolder();
        final TransferDialog dialog = new TransferDialog("正在下载", displayName, holder.token);
        transferBusy = true;
        final String useHost = host;
        final int usePort = port;
        final String useCode = authCode;

        transferPool.execute(() -> {
            OutputStream out = null;
            boolean success = false;
            try {
                out = resolver.openOutputStream(uri);
                if (out == null) throw new IOException("无法写入手机存储");
                LanApi.download(useHost, usePort, useCode, remotePath, out,
                        (done, total) -> dialog.progress(done, total), holder.token);
                out.flush();
                out.close();
                out = null;
                Downloader.finish(resolver, uri);
                success = true;
            } catch (Exception e) {
                if (!holder.token.isCanceled()) {
                    final String message = safeMessage(e);
                    ui.post(() -> toast("下载失败：" + message));
                }
            } finally {
                closeQuietly(out);
                if (!success) Downloader.delete(resolver, uri);
            }
            final boolean ok = success;
            ui.post(() -> {
                dialog.dismiss();
                transferBusy = false;
                if (ok) {
                    toast("已保存到「下载/LanDrop/" + displayName + "」");
                } else if (holder.token.isCanceled()) {
                    toast("已取消");
                }
            });
        });
    }

    // ------------------------------------------------------------ 上传

    private void pickFiles() {
        Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT);
        intent.addCategory(Intent.CATEGORY_OPENABLE);
        intent.setType("*/*");
        intent.putExtra(Intent.EXTRA_ALLOW_MULTIPLE, true);
        try {
            startActivityForResult(intent, REQUEST_PICK_FILES);
        } catch (Exception e) {
            toast("打不开文件选择器：" + safeMessage(e));
        }
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != REQUEST_PICK_FILES || resultCode != RESULT_OK || data == null) return;
        List<Uri> uris = new ArrayList<>();
        ClipData clip = data.getClipData();
        if (clip != null) {
            for (int i = 0; i < clip.getItemCount(); i++) {
                uris.add(clip.getItemAt(i).getUri());
            }
        } else if (data.getData() != null) {
            uris.add(data.getData());
        }
        uploadUris(uris);
    }

    private void uploadUris(final List<Uri> uris) {
        if (uris == null || uris.isEmpty()) return;
        if (transferBusy) {
            toast("正在传输，请等这次完成");
            return;
        }
        final CancelTokenHolder holder = new CancelTokenHolder();
        final TransferDialog dialog = new TransferDialog("正在上传", "", holder.token);
        transferBusy = true;
        final String useHost = host;
        final int usePort = port;
        final String useCode = authCode;
        final String remoteDir = currentPath;

        transferPool.execute(() -> {
            int ok = 0;
            int failed = 0;
            for (int index = 0; index < uris.size(); index++) {
                if (holder.token.isCanceled()) break;
                Uri uri = uris.get(index);
                String name = queryDisplayName(uri);
                long size = querySize(uri);
                File temp = null;
                InputStream in = null;
                try {
                    if (size <= 0) {
                        temp = copyToCache(uri, name);
                        size = temp.length();
                    }
                    in = temp != null ? new FileInputStream(temp) : getContentResolver().openInputStream(uri);
                    if (in == null) throw new IOException("无法读取所选文件");
                    dialog.setTitle("正在上传 " + (index + 1) + "/" + uris.size(), name);
                    LanApi.upload(useHost, usePort, useCode, remoteDir, name, in, size,
                            (done, total) -> dialog.progress(done, total), holder.token);
                    ok++;
                } catch (Exception e) {
                    if (holder.token.isCanceled()) break;
                    failed++;
                    final String message = safeMessage(e);
                    ui.post(() -> toast("上传 " + name + " 失败：" + message));
                } finally {
                    closeQuietly(in);
                    if (temp != null) temp.delete();
                }
            }
            final int okCount = ok;
            final int failedCount = failed;
            final boolean canceled = holder.token.isCanceled();
            ui.post(() -> {
                dialog.dismiss();
                transferBusy = false;
                if (okCount > 0) {
                    toast("已上传 " + okCount + " 个文件" + (failedCount > 0 ? "，失败 " + failedCount + " 个" : ""));
                    loadPath(currentPath);
                } else if (canceled) {
                    toast("已取消");
                }
            });
        });
    }

    private String queryDisplayName(Uri uri) {
        try (Cursor cursor = getContentResolver().query(uri, new String[]{OpenableColumns.DISPLAY_NAME},
                null, null, null)) {
            if (cursor != null && cursor.moveToFirst()) {
                String name = cursor.getString(0);
                if (name != null && !name.isEmpty()) return name;
            }
        } catch (Exception ignored) {
        }
        return "上传文件-" + System.currentTimeMillis();
    }

    private long querySize(Uri uri) {
        try (Cursor cursor = getContentResolver().query(uri, new String[]{OpenableColumns.SIZE},
                null, null, null)) {
            if (cursor != null && cursor.moveToFirst() && !cursor.isNull(0)) {
                return cursor.getLong(0);
            }
        } catch (Exception ignored) {
        }
        return -1;
    }

    private File copyToCache(Uri uri, String name) throws IOException {
        File file = new File(getCacheDir(), "upload-" + System.currentTimeMillis() + ".tmp");
        InputStream in = getContentResolver().openInputStream(uri);
        if (in == null) throw new IOException("无法读取文件");
        try (OutputStream out = new FileOutputStream(file)) {
            byte[] buffer = new byte[64 * 1024];
            int read;
            while ((read = in.read(buffer)) >= 0) {
                out.write(buffer, 0, read);
            }
            out.flush();
        } finally {
            closeQuietly(in);
        }
        return file;
    }

    // ------------------------------------------------------------ 操作菜单

    private void showItemMenu(final FileItem item) {
        final List<String> actions = new ArrayList<>();
        if (item.dir) {
            actions.add("进入文件夹");
        } else {
            actions.add("下载到手机");
        }
        actions.add("删除");
        new AlertDialog.Builder(this)
                .setTitle(item.name)
                .setItems(actions.toArray(new String[0]), (dialog, which) -> {
                    String action = actions.get(which);
                    if ("进入文件夹".equals(action)) {
                        loadPath(joinPath(currentPath, item.name));
                    } else if ("下载到手机".equals(action)) {
                        downloadItem(item);
                    } else {
                        confirmDelete(item);
                    }
                })
                .show();
    }

    private void confirmDelete(final FileItem item) {
        String target = joinPath(currentPath, item.name);
        new AlertDialog.Builder(this)
                .setTitle("删除")
                .setMessage("确定删除电脑上的「" + item.name + "」吗？删除后进不了回收站。")
                .setNegativeButton("取消", null)
                .setPositiveButton("删除", (dialog, which) -> deleteRemote(target))
                .show();
    }

    private void deleteRemote(final String remotePath) {
        pool.execute(() -> {
            try {
                LanApi.delete(host, port, authCode, remotePath);
                ui.post(() -> {
                    toast("已删除");
                    loadPath(currentPath);
                });
            } catch (Exception e) {
                final String message = safeMessage(e);
                ui.post(() -> toast("删除失败：" + message));
            }
        });
    }

    private void showMkdirDialog() {
        final EditText input = UiKit.input(this, "文件夹名称");
        input.setPadding(UiKit.dp(this, 14), UiKit.dp(this, 10), UiKit.dp(this, 14), UiKit.dp(this, 10));
        FrameLayout wrapper = new FrameLayout(this);
        int margin = UiKit.dp(this, 20);
        wrapper.setPadding(margin, UiKit.dp(this, 8), margin, 0);
        wrapper.addView(input, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));

        new AlertDialog.Builder(this)
                .setTitle("新建文件夹")
                .setView(wrapper)
                .setNegativeButton("取消", null)
                .setPositiveButton("创建", (dialog, which) -> {
                    String name = input.getText().toString().trim();
                    if (name.isEmpty()) {
                        toast("名称不能为空");
                        return;
                    }
                    pool.execute(() -> {
                        try {
                            LanApi.mkdir(host, port, authCode, currentPath, name);
                            ui.post(() -> {
                                toast("已创建");
                                loadPath(currentPath);
                            });
                        } catch (Exception e) {
                            final String message = safeMessage(e);
                            ui.post(() -> toast("创建失败：" + message));
                        }
                    });
                })
                .show();
    }

    // ------------------------------------------------------------ 传输进度对话框

    private final class CancelTokenHolder {
        final LanApi.CancelToken token = new LanApi.CancelToken();
    }

    private final class TransferDialog {
        private final AlertDialog dialog;
        private final TextView titleView;
        private final TextView detailView;
        private final ProgressBar bar;
        private long lastMegaByte;

        TransferDialog(String title, String detail, final LanApi.CancelToken token) {
            LinearLayout box = UiKit.column(MainActivity.this);
            int pad = UiKit.dp(MainActivity.this, 20);
            box.setPadding(pad, pad, pad, pad);

            titleView = UiKit.text(MainActivity.this, title, 16f, UiKit.INK, true);
            titleView.setSingleLine(true);
            titleView.setEllipsize(TextUtils.TruncateAt.MIDDLE);
            box.addView(titleView);

            detailView = UiKit.text(MainActivity.this, detail, 12.5f, UiKit.MUTED, false);
            detailView.setSingleLine(true);
            detailView.setEllipsize(TextUtils.TruncateAt.MIDDLE);
            LinearLayout.LayoutParams detailParams = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
            detailParams.topMargin = UiKit.dp(MainActivity.this, 4);
            box.addView(detailView, detailParams);

            bar = new ProgressBar(MainActivity.this, null, android.R.attr.progressBarStyleHorizontal);
            bar.setIndeterminate(true);
            bar.setMax(1000);
            LinearLayout.LayoutParams barParams = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MATCH_PARENT, UiKit.dp(MainActivity.this, 6));
            barParams.topMargin = UiKit.dp(MainActivity.this, 16);
            box.addView(bar, barParams);

            TextView cancel = UiKit.softButton(MainActivity.this, "取消");
            cancel.setOnClickListener(v -> token.cancel());
            LinearLayout.LayoutParams cancelParams = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
            cancelParams.topMargin = UiKit.dp(MainActivity.this, 14);
            cancelParams.gravity = Gravity.END;
            box.addView(cancel, cancelParams);

            dialog = new AlertDialog.Builder(MainActivity.this)
                    .setView(box)
                    .setCancelable(false)
                    .create();
            dialog.show();
        }

        void setTitle(final String title, final String detail) {
            ui.post(() -> {
                titleView.setText(title);
                detailView.setText(detail);
                bar.setIndeterminate(true);
            });
        }

        void progress(long done, long total) {
            final long doneValue = done;
            final long totalValue = total;
            if (doneValue - lastMegaByte < 256 * 1024 && doneValue != totalValue) return;
            lastMegaByte = doneValue;
            ui.post(() -> {
                if (totalValue > 0) {
                    bar.setIndeterminate(false);
                    bar.setProgress((int) Math.min(1000, doneValue * 1000 / totalValue));
                    detailView.setText(FileItem.humanSize(doneValue) + " / " + FileItem.humanSize(totalValue));
                } else {
                    bar.setIndeterminate(true);
                    detailView.setText(FileItem.humanSize(doneValue));
                }
            });
        }

        void dismiss() {
            try {
                if (dialog.isShowing()) dialog.dismiss();
            } catch (Exception ignored) {
            }
        }
    }

    // ------------------------------------------------------------ 列表适配器

    private final class FileAdapter extends BaseAdapter {
        @Override
        public int getCount() {
            return items.size();
        }

        @Override
        public Object getItem(int position) {
            return items.get(position);
        }

        @Override
        public long getItemId(int position) {
            return position;
        }

        @Override
        public View getView(int position, View convertView, ViewGroup parent) {
            ViewHolder holder;
            if (convertView == null) {
                LinearLayout row = UiKit.row(MainActivity.this);
                int padH = UiKit.dp(MainActivity.this, 14);
                int padV = UiKit.dp(MainActivity.this, 10);
                row.setPadding(padH, padV, padH, padV);
                row.setMinimumHeight(UiKit.dp(MainActivity.this, 56));
                row.setBackgroundColor(UiKit.WHITE);

                holder = new ViewHolder();
                holder.badge = UiKit.badge(MainActivity.this, "📄", 0xFFEEF3FF, 38);
                row.addView(holder.badge);

                LinearLayout textColumn = UiKit.column(MainActivity.this);
                LinearLayout.LayoutParams textParams = new LinearLayout.LayoutParams(0,
                        ViewGroup.LayoutParams.WRAP_CONTENT, 1f);
                textParams.leftMargin = UiKit.dp(MainActivity.this, 12);
                holder.name = UiKit.text(MainActivity.this, "", 15f, UiKit.INK, false);
                holder.name.setSingleLine(true);
                holder.name.setEllipsize(TextUtils.TruncateAt.MIDDLE);
                holder.meta = UiKit.text(MainActivity.this, "", 12f, UiKit.MUTED, false);
                textColumn.addView(holder.name);
                textColumn.addView(holder.meta);
                row.addView(textColumn, textParams);

                holder.chevron = UiKit.text(MainActivity.this, "›", 22f, Color.rgb(184, 194, 212), false);
                LinearLayout.LayoutParams chevronParams = new LinearLayout.LayoutParams(
                        ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
                chevronParams.leftMargin = UiKit.dp(MainActivity.this, 8);
                row.addView(holder.chevron, chevronParams);

                row.setTag(holder);
                convertView = row;
            } else {
                holder = (ViewHolder) convertView.getTag();
            }

            FileItem item = items.get(position);
            holder.name.setText(item.name);
            if (item.dir) {
                holder.badge.setText("📁");
                holder.badge.setBackground(UiKit.rounded(MainActivity.this, 0xFFFFF5D9, 19f));
                holder.meta.setText("文件夹");
                holder.chevron.setVisibility(View.VISIBLE);
            } else {
                holder.badge.setText("📄");
                holder.badge.setBackground(UiKit.rounded(MainActivity.this, 0xFFEEF3FF, 19f));
                holder.meta.setText(FileItem.humanSize(item.size) + " · " + FileItem.formatTime(item.mtime));
                holder.chevron.setVisibility(View.GONE);
            }
            return convertView;
        }
    }

    private static final class ViewHolder {
        TextView badge;
        TextView name;
        TextView meta;
        TextView chevron;
    }

    // ------------------------------------------------------------ 小工具

    private static String joinPath(String dir, String name) {
        return dir == null || dir.isEmpty() ? name : dir + "/" + name;
    }

    private static String parentOf(String path) {
        int index = path.lastIndexOf('/');
        return index < 0 ? "" : path.substring(0, index);
    }

    private static String safeMessage(Throwable error) {
        if (error == null) return "未知错误";
        String message = error.getMessage();
        if (message == null || message.isEmpty()) return error.getClass().getSimpleName();
        return message;
    }

    private static void closeQuietly(java.io.Closeable closeable) {
        if (closeable == null) return;
        try {
            closeable.close();
        } catch (Exception ignored) {
        }
    }

    private void toast(String message) {
        Toast.makeText(this, message, Toast.LENGTH_SHORT).show();
    }
}