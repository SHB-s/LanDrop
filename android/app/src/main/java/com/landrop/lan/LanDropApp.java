package com.landrop.lan;

import android.app.Application;

public class LanDropApp extends Application {
    @Override
    public void onCreate() {
        super.onCreate();
        CrashHandler.install(this);
    }
}