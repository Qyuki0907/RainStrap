using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace RainStrap
{
    internal static class WindowBoundsMotion
    {
        private static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached(
            "State", typeof(MotionState), typeof(WindowBoundsMotion), new PropertyMetadata(null));
        private static readonly DependencyProperty ProgressProperty = DependencyProperty.RegisterAttached(
            "Progress", typeof(double), typeof(WindowBoundsMotion), new PropertyMetadata(0.0, ProgressChanged));

        private sealed class MotionState
        {
            internal IntPtr Handle;
            internal NativeRect NativeStart, NativeTarget, LastFrame;
            internal Rect Start, Target;
            internal Action<double, Rect> Update;
            internal Action Complete;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            internal int Left;
            internal int Top;
            internal int Right;
            internal int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            internal int Size;
            internal NativeRect Monitor;
            internal NativeRect Work;
            internal int Flags;
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr handle, out NativeRect rectangle);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int left, int top, int width, int height, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr handle, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        internal static Rect CenteredTarget(Window window, double width, double height, double minimumWidth = 0, double minimumHeight = 0)
        {
            double centerX = window.Left + window.ActualWidth / 2;
            double centerY = window.Top + window.ActualHeight / 2;
            Rect work = Rect.Empty;
            if (window.Left >= -10000)
            {
                IntPtr handle = new WindowInteropHelper(window).Handle;
                NativeRect current;
                var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                if (handle != IntPtr.Zero && GetWindowRect(handle, out current) &&
                    GetMonitorInfo(MonitorFromWindow(handle, 2), ref info))
                {
                    Matrix device = DeviceTransform(window);
                    work = new Rect(window.Left + (info.Work.Left - current.Left) / device.M11,
                        window.Top + (info.Work.Top - current.Top) / device.M22,
                        (info.Work.Right - info.Work.Left) / device.M11, (info.Work.Bottom - info.Work.Top) / device.M22);
                }
                else
                {
                    work = SystemParameters.WorkArea;
                }
            }
            if (!work.IsEmpty) {
                width = Math.Min(width, Math.Max(minimumWidth, work.Width));
                height = Math.Min(height, Math.Max(minimumHeight, work.Height));
                centerX = width > work.Width ? work.Left + work.Width / 2 :
                    Math.Max(work.Left + width / 2, Math.Min(work.Right - width / 2, centerX));
                centerY = height > work.Height ? work.Top + work.Height / 2 :
                    Math.Max(work.Top + height / 2, Math.Min(work.Bottom - height / 2, centerY));
            }
            return new Rect(centerX - width / 2, centerY - height / 2, width, height);
        }

        internal static void Animate(Window window, Rect start, Rect target, int milliseconds, Action<double, Rect> update, Action completed)
        {
            Stop(window);
            IntPtr handle = new WindowInteropHelper(window).Handle;
            NativeRect current;
            if (handle == IntPtr.Zero || !GetWindowRect(handle, out current)) throw new Win32Exception(Marshal.GetLastWin32Error());
            Matrix device = DeviceTransform(window);
            int left = current.Left + Round((target.Left - start.Left) * device.M11);
            int top = current.Top + Round((target.Top - start.Top) * device.M22);
            var state = new MotionState {
                Handle = handle, NativeStart = current, LastFrame = current,
                NativeTarget = new NativeRect { Left = left, Top = top,
                    Right = left + Round(target.Width * device.M11), Bottom = top + Round(target.Height * device.M22) },
                Start = start, Target = target,
                Update = update, Complete = completed
            };
            window.SetValue(StateProperty, state);
            Apply(state, 0);
            var progress = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(milliseconds)) {
                FillBehavior = FillBehavior.HoldEnd
            };
            progress.Completed += delegate {
                if (!Object.ReferenceEquals(window.GetValue(StateProperty), state)) return;
                Apply(state, 1);
                Stop(window);
                if (state.Complete != null) state.Complete();
            };
            window.BeginAnimation(ProgressProperty, progress);
        }

        internal static void Stop(Window window)
        {
            window.ClearValue(StateProperty);
            window.BeginAnimation(ProgressProperty, null);
            window.ClearValue(ProgressProperty);
        }

        internal static bool IsAnimating(Window window) { return window.GetValue(StateProperty) != null; }

        internal static void Complete(Window window)
        {
            var state = window.GetValue(StateProperty) as MotionState;
            if (state != null && state.Complete != null) state.Complete();
        }

        private static void ProgressChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs)
        {
            var state = sender.GetValue(StateProperty) as MotionState;
            if (state != null) Apply(state, (double)eventArgs.NewValue);
        }

        private static void Apply(MotionState state, double progress)
        {
            double eased = progress * progress * (3 - 2 * progress);
            var frame = new Rect(
                state.Start.X + (state.Target.X - state.Start.X) * eased,
                state.Start.Y + (state.Target.Y - state.Start.Y) * eased,
                state.Start.Width + (state.Target.Width - state.Start.Width) * eased,
                state.Start.Height + (state.Target.Height - state.Start.Height) * eased);
            if (state.Update != null) state.Update(progress, frame);
            var start = state.NativeStart;
            var target = state.NativeTarget;
            var next = new NativeRect {
                Left = Round(start.Left + (target.Left - start.Left) * eased),
                Top = Round(start.Top + (target.Top - start.Top) * eased),
                Right = Round(start.Right + (target.Right - start.Right) * eased),
                Bottom = Round(start.Bottom + (target.Bottom - start.Bottom) * eased)
            };
            var previous = state.LastFrame;
            if (next.Left == previous.Left && next.Top == previous.Top && next.Right == previous.Right && next.Bottom == previous.Bottom) return;
            if (SetWindowPos(state.Handle, IntPtr.Zero, next.Left, next.Top, next.Right - next.Left, next.Bottom - next.Top, 0x0214))
                state.LastFrame = next;
        }

        private static Matrix DeviceTransform(Window window)
        {
            PresentationSource source = PresentationSource.FromVisual(window);
            return source == null || source.CompositionTarget == null ? Matrix.Identity : source.CompositionTarget.TransformToDevice;
        }

        private static int Round(double value) { return (int)Math.Round(value, MidpointRounding.AwayFromZero); }
    }
}
