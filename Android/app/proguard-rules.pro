# ProGuard / R8 Rules for Daily Android (release & debugOptimized)

# Preserve readable stack traces for diagnostics
-keepattributes SourceFile,LineNumberTable
-renamesourcefileattribute SourceFile

# Kotlinx Serialization
-keepattributes *Annotation*, InnerClasses, Signature, EnclosingMethod
-dontnote kotlinx.serialization.SerializationKt
-keepclassmembers class * {
    *** Companion;
}
-keepclasseswithmembers class * {
    kotlinx.serialization.KSerializer serializer(...);
}
-keepclassmembers class * {
    @kotlinx.serialization.Serializable <fields>;
    @kotlinx.serialization.Serializable class *;
}
-keep class **$$serializer { *; }

# Keep Daily Domain, Database Entity, and Network Models
-keep class com.intellidream.daily.model.** { *; }
-keep class com.intellidream.daily.database.entity.** { *; }
-keep class com.intellidream.daily.network.** { *; }

# Room Database & DAOs
-keep class * extends androidx.room.RoomDatabase
-keep @androidx.room.Entity class *
-keep class com.intellidream.daily.database.**_Impl { *; }
-keepclassmembers class * extends androidx.room.RoomDatabase {
    <init>(...);
}

# Jetpack Glance AppWidgets, Receivers, and ActionCallbacks
-keep class com.intellidream.daily.glance.** { *; }
-keep class * extends androidx.glance.appwidget.action.ActionCallback { *; }
-keep class * extends androidx.glance.appwidget.GlanceAppWidgetReceiver { *; }
-keep class * extends androidx.glance.appwidget.GlanceAppWidget { *; }

# WorkManager & Notification Receivers
-keep class com.intellidream.daily.health.HealthSyncWorker { *; }
-keep class * extends androidx.work.CoroutineWorker { *; }
-keep class * extends androidx.work.InputMerger { public <init>(); }
-keep class * extends android.content.BroadcastReceiver { *; }
-keep class com.intellidream.daily.tagdos.** { *; }

# WebView JavascriptInterface bridges (Medium, Substack, Prism)
-keepclassmembers class * {
    @android.webkit.JavascriptInterface <methods>;
}

# Supabase, Ktor, OkHttp & Health Connect
-keep class io.github.jan.supabase.** { *; }
-keep class io.ktor.** { *; }
-keep class androidx.health.connect.** { *; }

-dontwarn io.ktor.**
-dontwarn kotlinx.coroutines.**
-dontwarn okhttp3.**
-dontwarn okio.**
-dontwarn org.slf4j.**
-dontwarn java.lang.invoke.**
-dontwarn javax.naming.**
-dontwarn org.codehaus.**
-dontwarn com.sun.jna.**
-dontwarn android.hardware.display.**
