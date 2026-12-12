using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
namespace RainStrap {
internal static class NativeBackdrop {
 [StructLayout(LayoutKind.Sequential)] private struct Margins {public int Left,Right,Top,Bottom;}
 [StructLayout(LayoutKind.Sequential)] private struct Accent {public int State,Flags,Color,Animation;}
 [StructLayout(LayoutKind.Sequential)] private struct CompositionData {public int Attribute;public IntPtr Data;public int Size;}
 [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
 [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Margins margins);
 [DllImport("user32.dll")] private static extern int SetWindowCompositionAttribute(IntPtr hwnd,ref CompositionData data);
 internal static string Apply(Window window,string theme,bool dark){if(window.AllowsTransparency)return theme=="Acrylic"||theme=="Mica"?"平滑透明圆角模式：使用主题渐变玻璃底板，系统 Acrylic / Mica 暂不可用。":"ok";IntPtr hwnd=new WindowInteropHelper(window).Handle;if(hwnd==IntPtr.Zero)return "窗口显示后应用材质。";try{int none=1;DwmSetWindowAttribute(hwnd,38,ref none,4);int useDark=dark?1:0;DwmSetWindowAttribute(hwnd,20,ref useDark,4);var clear=new Accent();SetAccent(hwnd,clear);var margins=new Margins();DwmExtendFrameIntoClientArea(hwnd,ref margins);var source=HwndSource.FromHwnd(hwnd);if(source!=null)source.CompositionTarget.BackgroundColor=Colors.Transparent;if(theme!="Acrylic"&&theme!="Mica")return "ok";int backdrop=theme=="Mica"?2:3;if(DwmSetWindowAttribute(hwnd,38,ref backdrop,4)==0){margins=new Margins{Left=-1,Right=-1,Top=-1,Bottom=-1};DwmExtendFrameIntoClientArea(hwnd,ref margins);return "ok";}if(theme=="Acrylic"&&SetAccent(hwnd,new Accent{State=4,Flags=2,Color=unchecked((int)0xB8F2E4D8)})!=0)return "ok";return "当前系统不支持所选材质，已回退 Rain 渐变。";}catch(EntryPointNotFoundException){return "系统材质不可用，已回退 Rain 渐变。";}catch(DllNotFoundException){return "系统材质不可用，已回退 Rain 渐变。";}}
 private static int SetAccent(IntPtr hwnd,Accent accent){IntPtr p=Marshal.AllocHGlobal(Marshal.SizeOf(accent));try{Marshal.StructureToPtr(accent,p,false);var data=new CompositionData{Attribute=19,Data=p,Size=Marshal.SizeOf(accent)};return SetWindowCompositionAttribute(hwnd,ref data);}finally{Marshal.FreeHGlobal(p);}}
}
}
