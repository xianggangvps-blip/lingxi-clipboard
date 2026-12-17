package cn.jintie.lan;
import android.os.ParcelFileDescriptor;
oneway interface IChanges {
    void copied(String text);
    void picture(in ParcelFileDescriptor content);
}
