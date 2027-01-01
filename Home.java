package com.mirrorhp.desk;

import android.app.Activity;
import android.app.ActivityOptions;
import android.content.ComponentName;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.content.pm.ResolveInfo;
import android.graphics.Color;
import android.graphics.Point;
import android.graphics.Rect;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.os.Bundle;
import android.text.Editable;
import android.text.TextUtils;
import android.text.TextWatcher;
import android.view.Gravity;
import android.view.View;
import android.util.DisplayMetrics;
import android.view.ViewGroup;
import android.view.WindowManager;
import android.widget.*;
import java.text.Collator;
import java.util.*;

/** Desktop sederhana ala DeX: ikon di desktop, menu Start, dan taskbar. */
public class Home extends Activity {
    static class Item { String name; ComponentName component; Drawable icon; }

    private final List<Item> all = new ArrayList<Item>();
    private final List<Item> recent = new ArrayList<Item>();
    private GridView drawer;
    private LinearLayout desktop, menu, running;
    private TextView battery;
    private EditText search;
    private SharedPreferences prefs;
    private int opened;
    private View desk;
    private TextView startButton;

    private int dp(int v) { return (int) (v * getResources().getDisplayMetrics().density + 0.5f); }

    private GradientDrawable shape(int color, int radius) {
        GradientDrawable d = new GradientDrawable();
        d.setColor(color);
        d.setCornerRadius(dp(radius));
        return d;
    }

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        prefs = getSharedPreferences("desk", MODE_PRIVATE);
        FrameLayout root = new FrameLayout(this);
        desk = root;
        getExternalFilesDir(null); // laptop menaruh wallpaper di sini
        root.setBackground(new GradientDrawable(GradientDrawable.Orientation.TL_BR,
                new int[] { 0xff1e2a5a, 0xff3b1f6b, 0xff0d0f1a }));

        // Ikon desktop disusun ke bawah dulu, baru ke kanan, seperti DeX.
        desktop = new LinearLayout(this);
        HorizontalScrollView scroll = new HorizontalScrollView(this);
        scroll.addView(desktop);
        FrameLayout.LayoutParams full = new FrameLayout.LayoutParams(-1, -1);
        full.setMargins(dp(12), dp(10), dp(12), dp(56));
        root.addView(scroll, full);

        // Menu app: panel di tengah dengan pencarian di atas.
        menu = new LinearLayout(this);
        menu.setOrientation(LinearLayout.VERTICAL);
        menu.setBackground(shape(0xf21b1d24, 24));
        menu.setPadding(dp(20), dp(14), dp(20), dp(14));
        menu.setElevation(dp(16));
        menu.setClickable(true);
        menu.setVisibility(View.GONE);
        search = new EditText(this);
        search.setHint("Cari aplikasi");
        search.setSingleLine(true);
        search.setGravity(Gravity.CENTER);
        search.setTextColor(Color.WHITE);
        search.setHintTextColor(0xff9aa0ae);
        search.setBackground(shape(0xff2c2f3a, 20));
        search.setPadding(dp(16), dp(8), dp(16), dp(8));
        search.addTextChangedListener(new TextWatcher() {
            public void beforeTextChanged(CharSequence s, int a, int b, int c) { }
            public void onTextChanged(CharSequence s, int a, int b, int c) { show(); }
            public void afterTextChanged(Editable s) { }
        });
        LinearLayout.LayoutParams field = new LinearLayout.LayoutParams(dp(320), -2);
        field.gravity = Gravity.CENTER_HORIZONTAL;
        field.bottomMargin = dp(10);
        menu.addView(search, field);
        drawer = grid();
        menu.addView(drawer, new LinearLayout.LayoutParams(-1, 0, 1));
        DisplayMetrics screen = getResources().getDisplayMetrics();
        FrameLayout.LayoutParams m = new FrameLayout.LayoutParams(Math.min(dp(760), screen.widthPixels - dp(32)), -1,
                Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL);
        m.setMargins(0, dp(40), 0, dp(62));
        root.addView(menu, m);

        LinearLayout bar = new LinearLayout(this);
        bar.setBackgroundColor(0xf0101116);
        bar.setGravity(Gravity.CENTER_VERTICAL);
        bar.setPadding(dp(6), 0, dp(14), 0);
        TextView apps = barButton("\u2637");
        startButton = apps;
        apps.setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                menu.setVisibility(menu.getVisibility() == View.VISIBLE ? View.GONE : View.VISIBLE);
                search.setText("");
            }
        });
        bar.addView(apps, new LinearLayout.LayoutParams(dp(44), dp(40)));
        TextView home = barButton("\u25A2");
        home.setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) { menu.setVisibility(View.GONE); send("@home"); }
        });
        bar.addView(home, new LinearLayout.LayoutParams(dp(44), dp(40)));
        running = new LinearLayout(this);
        running.setPadding(dp(10), 0, 0, 0);
        bar.addView(running, new LinearLayout.LayoutParams(0, -2, 1));
        battery = new TextView(this);
        battery.setTextColor(Color.WHITE);
        battery.setTextSize(12);
        battery.setPadding(0, 0, dp(14), 0);
        bar.addView(battery);
        TextClock clock = new TextClock(this);
        clock.setFormat24Hour("HH:mm\ndd/MM/yyyy");
        clock.setFormat12Hour("HH:mm\ndd/MM/yyyy");
        clock.setTextColor(Color.WHITE);
        clock.setTextSize(12);
        clock.setGravity(Gravity.RIGHT);
        bar.addView(clock);
        root.addView(bar, new FrameLayout.LayoutParams(-1, dp(52), Gravity.BOTTOM));
        TextView version = new TextView(this);
        version.setText("Mirror Desktop v19");
        version.setTextColor(0x99ffffff);
        version.setTextSize(11);
        FrameLayout.LayoutParams corner = new FrameLayout.LayoutParams(-2, -2, Gravity.TOP | Gravity.RIGHT);
        corner.setMargins(0, dp(8), dp(12), 0);
        root.addView(version, corner);
        setContentView(root);
    }

    private TextView barButton(String symbol) {
        TextView v = new TextView(this);
        v.setText(symbol);
        v.setTextColor(Color.WHITE);
        v.setTextSize(20);
        v.setGravity(Gravity.CENTER);
        return v;
    }

    /** Minta laptop menjalankan sesuatu (app biasa gak boleh melakukannya di layar virtual). */
    private void send(String command) {
        String token = getIntent().getStringExtra("token");
        if (token != null) android.util.Log.e("MirrorDesk", token + " " + command);
    }

    @Override protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        setIntent(intent); // token terbaru dari laptop
    }

    @Override protected void onResume() {
        super.onResume();
        theme();
        Intent status = registerReceiver(null, new android.content.IntentFilter(Intent.ACTION_BATTERY_CHANGED));
        if (status != null) battery.setText("\u26A1 " + status.getIntExtra("level", 0) * 100 / Math.max(1, status.getIntExtra("scale", 100)) + "%");
        load();
        show();
    }

    @Override public void onBackPressed() { menu.setVisibility(View.GONE); }

    /** Wallpaper dan warna kiriman laptop. */
    private void theme() {
        int accent = getIntent().getIntExtra("accent", 0xff7c5cf0);
        startButton.setBackground(shape(accent, 14));
        java.io.File file = new java.io.File(getExternalFilesDir(null), "wallpaper");
        android.graphics.BitmapFactory.Options small = new android.graphics.BitmapFactory.Options();
        small.inJustDecodeBounds = true;
        android.graphics.BitmapFactory.decodeFile(file.getPath(), small);
        small.inSampleSize = Math.max(1, Math.max(small.outWidth, small.outHeight) / 1920);
        small.inJustDecodeBounds = false;
        android.graphics.Bitmap picture = android.graphics.BitmapFactory.decodeFile(file.getPath(), small);
        if (picture != null) desk.setBackground(new android.graphics.drawable.BitmapDrawable(getResources(), picture));
        else desk.setBackground(new GradientDrawable(GradientDrawable.Orientation.TL_BR,
                new int[] { 0xff1e2a5a, (accent & 0x007f7f7f) | 0xff000000, 0xff0d0f1a }));
    }

    private void load() {
        PackageManager pm = getPackageManager();
        Intent main = new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER);
        all.clear();
        for (ResolveInfo r : pm.queryIntentActivities(main, 0)) {
            Item i = new Item();
            i.name = r.loadLabel(pm).toString();
            i.component = new ComponentName(r.activityInfo.packageName, r.activityInfo.name);
            i.icon = r.loadIcon(pm);
            all.add(i);
        }
        final Collator order = Collator.getInstance();
        Collections.sort(all, new Comparator<Item>() {
            public int compare(Item a, Item b) { return order.compare(a.name, b.name); }
        });
    }

    private Set<String> pins() {
        return new HashSet<String>(prefs.getStringSet("pins", new HashSet<String>(Arrays.asList(
                "com.google.android.youtube", "com.android.chrome", "com.whatsapp",
                "com.android.settings", "com.android.vending"))));
    }

    private void show() {
        Set<String> pins = pins();
        String q = search.getText().toString().toLowerCase();
        List<Item> pinned = new ArrayList<Item>(), found = new ArrayList<Item>();
        for (Item i : all) {
            if (pins.contains(i.component.getPackageName())) pinned.add(i);
            if (i.name.toLowerCase().contains(q)) found.add(i);
        }
        fillDesktop(pinned);
        drawer.setAdapter(adapter(found));
    }

    private GridView grid() {
        GridView g = new GridView(this);
        g.setNumColumns(GridView.AUTO_FIT);
        g.setColumnWidth(dp(96));
        g.setVerticalSpacing(dp(12));
        g.setStretchMode(GridView.STRETCH_COLUMN_WIDTH);
        return g;
    }

    private void fillDesktop(List<Item> items) {
        desktop.removeAllViews();
        int rows = Math.max(1, (getResources().getDisplayMetrics().heightPixels - dp(76)) / dp(96));
        BaseAdapter cells = adapter(items);
        LinearLayout column = null;
        for (int i = 0; i < items.size(); i++) {
            if (i % rows == 0) {
                column = new LinearLayout(this);
                column.setOrientation(LinearLayout.VERTICAL);
                desktop.addView(column, new LinearLayout.LayoutParams(dp(88), -2));
            }
            column.addView(cells.getView(i, null, column), new LinearLayout.LayoutParams(-1, dp(96)));
        }
    }

    private BaseAdapter adapter(final List<Item> items) {
        return new BaseAdapter() {
            public int getCount() { return items.size(); }
            public Object getItem(int p) { return items.get(p); }
            public long getItemId(int p) { return p; }
            public View getView(int p, View old, ViewGroup parent) {
                final Item item = items.get(p);
                LinearLayout cell = new LinearLayout(Home.this);
                cell.setOrientation(LinearLayout.VERTICAL);
                cell.setGravity(Gravity.CENTER_HORIZONTAL);
                cell.setPadding(dp(4), dp(8), dp(4), dp(4));
                cell.addView(icon(item), new LinearLayout.LayoutParams(dp(46), dp(46)));
                TextView name = new TextView(Home.this);
                name.setText(item.name);
                name.setTextColor(Color.WHITE);
                name.setTextSize(12);
                name.setGravity(Gravity.CENTER);
                name.setMaxLines(2);
                name.setEllipsize(TextUtils.TruncateAt.END);
                cell.addView(name);
                cell.setOnClickListener(new View.OnClickListener() {
                    public void onClick(View v) { open(item); }
                });
                cell.setOnLongClickListener(new View.OnLongClickListener() {
                    public boolean onLongClick(View v) { togglePin(item); return true; }
                });
                return cell;
            }
        };
    }

    private ImageView icon(Item item) {
        ImageView v = new ImageView(this);
        v.setImageDrawable(item.icon);
        return v;
    }

    private void togglePin(Item item) {
        Set<String> pins = pins();
        String pkg = item.component.getPackageName();
        boolean added = !pins.remove(pkg);
        if (added) pins.add(pkg);
        prefs.edit().putStringSet("pins", pins).apply();
        Toast.makeText(this, added ? "Disematkan di desktop" : "Dilepas dari desktop", Toast.LENGTH_SHORT).show();
        show();
    }

    private void open(final Item item) {
        Intent intent = new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER)
                .setComponent(item.component).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
        Point size = new Point();
        getWindowManager().getDefaultDisplay().getSize(size);
        int w = size.x * 3 / 5, h = (size.y - dp(48)) * 4 / 5;
        int step = dp(28) * (opened++ % 5);
        Rect bounds = new Rect(size.x / 6 + step, dp(20) + step, size.x / 6 + step + w, dp(20) + step + h);
        ActivityOptions options = ActivityOptions.makeBasic();
        try {
            // API 24/26, dipanggil lewat reflection karena SDK build-nya lebih lama.
            ActivityOptions.class.getMethod("setLaunchBounds", Rect.class).invoke(options, bounds);
            ActivityOptions.class.getMethod("setLaunchDisplayId", int.class)
                    .invoke(options, getWindowManager().getDefaultDisplay().getDisplayId());
        } catch (Exception ignored) { }
        // Selalu lewat laptop kalau bisa: cuma dia yang bisa maksa app jadi jendela mengambang.
        if (getIntent().getStringExtra("token") != null) {
            send(item.component.flattenToString());
        } else try {
            startActivity(intent, options.toBundle());
        } catch (SecurityException e) {
            // Android melarang app biasa membuka app lain di layar virtual: minta laptop yang buka.
            String token = getIntent().getStringExtra("token");
            if (token == null) {
                Toast.makeText(this, "Klik Mulai Desktop lagi di laptop", Toast.LENGTH_LONG).show();
                return;
            }
            android.util.Log.e("MirrorDesk", token + " " + item.component.flattenToString());
            Toast.makeText(this, "Membuka " + item.name + "...", Toast.LENGTH_SHORT).show();
        } catch (Exception e) {
            Toast.makeText(this, "Gak bisa dibuka: " + e.getMessage(), Toast.LENGTH_LONG).show();
            return;
        }
        menu.setVisibility(View.GONE);
        recent.remove(item);
        for (Iterator<Item> it = recent.iterator(); it.hasNext();)
            if (it.next().component.equals(item.component)) it.remove();
        recent.add(item);
        if (recent.size() > 8) recent.remove(0);
        drawRunning();
    }

    private void drawRunning() {
        running.removeAllViews();
        for (final Item r : recent) {
            LinearLayout slot = new LinearLayout(this);
            slot.setOrientation(LinearLayout.VERTICAL);
            slot.setGravity(Gravity.CENTER_HORIZONTAL);
            slot.addView(icon(r), new LinearLayout.LayoutParams(dp(32), dp(32)));
            View dot = new View(this);
            dot.setBackground(shape(Color.WHITE, 2));
            LinearLayout.LayoutParams mark = new LinearLayout.LayoutParams(dp(14), dp(3));
            mark.topMargin = dp(3);
            slot.addView(dot, mark);
            slot.setOnClickListener(new View.OnClickListener() {
                public void onClick(View x) { open(r); }
            });
            slot.setOnLongClickListener(new View.OnLongClickListener() {
                public boolean onLongClick(View x) {
                    send("@close " + r.component.getPackageName());
                    recent.remove(r);
                    drawRunning();
                    return true;
                }
            });
            running.addView(slot, new LinearLayout.LayoutParams(dp(46), -2));
        }
    }
}
