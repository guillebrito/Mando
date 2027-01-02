package com.guillebrito.mando.remote;

import android.annotation.SuppressLint;
import android.app.Activity;
import android.content.Intent;
import android.content.pm.ApplicationInfo;
import android.graphics.Color;
import android.graphics.Insets;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.SystemClock;
import android.view.DisplayCutout;
import android.view.View;
import android.view.ViewGroup;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.view.WindowManager;
import android.webkit.ValueCallback;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;
import android.widget.Toast;

import androidx.webkit.WebViewAssetLoader;

import java.io.ByteArrayInputStream;
import java.util.Collections;

/**
 * Portrait edge-to-edge Matte Slate WebView host for Mando Remote.
 */
public class MainActivity extends Activity {

    private static final int DEFAULT_BG_COLOR = 0xFF111317;
    private static final String ASSET_ORIGIN = "appassets.androidplatform.net";
    private static final String START_URL = "http://appassets.androidplatform.net/assets/index.html";
    private static final long BACK_EXIT_WINDOW_MS = 2000L;

    private FrameLayout rootLayout;
    private WebView webView;
    private RemoteBridge bridge;
    private WebViewAssetLoader assetLoader;
    private long lastBackPressMs = 0L;
    private int safeTopDp = 0;
    private int safeBottomDp = 0;
    private boolean webViewPaused = false;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);

        configureEdgeToEdgeWindow();

        FrameLayout root = new FrameLayout(this);
        rootLayout = root;
        root.setBackgroundColor(DEFAULT_BG_COLOR);
        root.setLayoutParams(new ViewGroup.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT));

        webView = new WebView(this);
        webView.setBackgroundColor(DEFAULT_BG_COLOR);
        webView.setOverScrollMode(View.OVER_SCROLL_NEVER);
        webView.setHorizontalScrollBarEnabled(false);
        webView.setVerticalScrollBarEnabled(false);
        root.addView(webView, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT));
        setContentView(root);

        if ((getApplicationInfo().flags & ApplicationInfo.FLAG_DEBUGGABLE) != 0) {
            WebView.setWebContentsDebuggingEnabled(true);
        }

        configureWebViewSettings(webView.getSettings());

        assetLoader = new WebViewAssetLoader.Builder()
                .setHttpAllowed(true)
                .addPathHandler("/assets/", new WebViewAssetLoader.AssetsPathHandler(this))
                .build();

        bridge = new RemoteBridge(this, webView);
        webView.addJavascriptInterface(bridge, "MandoRemote");

        root.setOnApplyWindowInsetsListener(new View.OnApplyWindowInsetsListener() {
            @Override
            public WindowInsets onApplyWindowInsets(View v, WindowInsets insets) {
                updateSafeInsetsFromWindow(insets);
                return insets;
            }
        });
        root.requestApplyInsets();

        webView.setWebViewClient(new WebViewClient() {
            @Override
            public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
                Uri uri = (request != null) ? request.getUrl() : null;
                if (uri != null && ASSET_ORIGIN.equalsIgnoreCase(uri.getHost())) {
                    WebResourceResponse resp = assetLoader.shouldInterceptRequest(uri);
                    return resp != null ? resp : emptyNotFoundResponse();
                }
                return super.shouldInterceptRequest(view, request);
            }

            @Override
            public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                Uri uri = (request != null) ? request.getUrl() : null;
                if (uri != null && ASSET_ORIGIN.equalsIgnoreCase(uri.getHost())) {
                    return false;
                }
                if (uri != null) {
                    String scheme = uri.getScheme();
                    if ("http".equalsIgnoreCase(scheme) || "https".equalsIgnoreCase(scheme)) {
                        try {
                            startActivity(new Intent(Intent.ACTION_VIEW, uri));
                        } catch (Exception ignored) {
                        }
                    }
                }
                return true;
            }

            @Override
            public void onPageFinished(WebView view, String url) {
                super.onPageFinished(view, url);
                if (bridge != null) {
                    bridge.updateSafeInsets(safeTopDp, safeBottomDp);
                    bridge.pushDiscoveryStateToJs();
                }
            }
        });

        webView.loadUrl(START_URL);
    }

    @SuppressWarnings("deprecation")
    private void configureEdgeToEdgeWindow() {
        getWindow().setStatusBarColor(Color.TRANSPARENT);
        getWindow().setNavigationBarColor(Color.TRANSPARENT);
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
            WindowManager.LayoutParams lp = getWindow().getAttributes();
            lp.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
            getWindow().setAttributes(lp);
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            getWindow().setNavigationBarContrastEnforced(false);
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            getWindow().setDecorFitsSystemWindows(false);
            getWindow().getDecorView();
            WindowInsetsController controller = getWindow().getInsetsController();
            if (controller != null) {
                controller.setSystemBarsAppearance(
                        0,
                        WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS
                                | WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS);
            }
        } else {
            getWindow().getDecorView().setSystemUiVisibility(
                    View.SYSTEM_UI_FLAG_LAYOUT_STABLE
                            | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN
                            | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION);
        }
    }

    @SuppressWarnings("deprecation")
    private void updateSafeInsetsFromWindow(WindowInsets insets) {
        if (insets == null) return;
        float density = getResources().getDisplayMetrics().density;
        if (density <= 0f) density = 1f;

        int topPx;
        int bottomPx;
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            Insets sys = insets.getInsets(
                    WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
            topPx = sys.top;
            bottomPx = sys.bottom;
        } else {
            topPx = insets.getSystemWindowInsetTop();
            bottomPx = insets.getSystemWindowInsetBottom();
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
                DisplayCutout cutout = insets.getDisplayCutout();
                if (cutout != null) {
                    topPx = Math.max(topPx, cutout.getSafeInsetTop());
                    bottomPx = Math.max(bottomPx, cutout.getSafeInsetBottom());
                }
            }
        }

        safeTopDp = Math.max(0, Math.round(topPx / density));
        safeBottomDp = Math.max(0, Math.round(bottomPx / density));
        if (bridge != null) {
            bridge.updateSafeInsets(safeTopDp, safeBottomDp);
        }
    }

    @SuppressLint("SetJavaScriptEnabled")
    private void configureWebViewSettings(WebSettings s) {
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setMixedContentMode(WebSettings.MIXED_CONTENT_ALWAYS_ALLOW);
        s.setCacheMode(WebSettings.LOAD_DEFAULT);
        s.setAllowFileAccess(false);
        s.setAllowContentAccess(false);
    }

    private static WebResourceResponse emptyNotFoundResponse() {
        return new WebResourceResponse(
                "text/plain",
                "UTF-8",
                404,
                "Not Found",
                Collections.<String, String>emptyMap(),
                new ByteArrayInputStream(new byte[0]));
    }

    @SuppressWarnings("deprecation")
    @Override
    public void onBackPressed() {
        if (webView == null || webViewPaused) {
            handleExitBackPress();
            return;
        }
        try {
            webView.evaluateJavascript(
                    "(function(){return !!(window.handleAndroidBackButton && window.handleAndroidBackButton());})()",
                    new ValueCallback<String>() {
                        @Override
                        public void onReceiveValue(String value) {
                            if (isFinishing() || isDestroyed()) return;
                            if ("true".equals(value)) {
                                lastBackPressMs = 0L;
                                return;
                            }
                            handleExitBackPress();
                        }
                    });
            return;
        } catch (Exception ignored) {
        }
        handleExitBackPress();
    }

    private void handleExitBackPress() {
        long now = SystemClock.elapsedRealtime();
        if (lastBackPressMs > 0L && (now - lastBackPressMs) <= BACK_EXIT_WINDOW_MS) {
            lastBackPressMs = 0L;
            finish();
        } else {
            lastBackPressMs = now;
            try {
                Toast.makeText(this, "Tocá Atrás de nuevo para salir", Toast.LENGTH_SHORT).show();
            } catch (Exception ignored) {
            }
        }
    }

    @Override
    protected void onResume() {
        super.onResume();
        if (webView != null && webViewPaused) {
            webViewPaused = false;
            webView.resumeTimers();
            webView.onResume();
        }
        if (bridge != null) {
            bridge.onHostResume();
        }
    }

    @Override
    protected void onPause() {
        if (bridge != null) {
            bridge.onHostPause();
        }
        if (webView != null && !webViewPaused) {
            webViewPaused = true;
            webView.onPause();
            webView.pauseTimers();
        }
        super.onPause();
    }

    @Override
    protected void onDestroy() {
        if (rootLayout != null) {
            rootLayout.setOnApplyWindowInsetsListener(null);
            rootLayout = null;
        }
        if (bridge != null) {
            bridge.destroy();
            bridge = null;
        }
        if (webView != null) {
            try {
                webView.stopLoading();
                webView.removeJavascriptInterface("MandoRemote");
                webView.setWebViewClient(null);
                webView.loadUrl("about:blank");
                ViewGroup parent = (ViewGroup) webView.getParent();
                if (parent != null) parent.removeView(webView);
                webView.destroy();
            } catch (Exception ignored) {
            }
            webView = null;
        }
        super.onDestroy();
    }
}
