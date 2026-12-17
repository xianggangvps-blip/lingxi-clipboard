package cn.jintie.lan;
import cn.jintie.lan.IChanges;
interface IReader {
    void destroy() = 2;
    boolean watch(IChanges listener) = 1;
}
