using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;

namespace RainStrap
{
    internal sealed class BackgroundColorEffect : ShaderEffect
    {
        private static readonly PixelShader Shader = LoadShader();
        public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty("Input", typeof(BackgroundColorEffect), 0);
        public static readonly DependencyProperty LevelsProperty = DependencyProperty.Register("Levels", typeof(Point4D), typeof(BackgroundColorEffect), new UIPropertyMetadata(new Point4D(0, 1, 1, 0), PixelShaderConstantCallback(0)));
        public static readonly DependencyProperty Row0Property = DependencyProperty.Register("Row0", typeof(Point4D), typeof(BackgroundColorEffect), new UIPropertyMetadata(new Point4D(1, 0, 0, 0), PixelShaderConstantCallback(1)));
        public static readonly DependencyProperty Row1Property = DependencyProperty.Register("Row1", typeof(Point4D), typeof(BackgroundColorEffect), new UIPropertyMetadata(new Point4D(0, 1, 0, 0), PixelShaderConstantCallback(2)));
        public static readonly DependencyProperty Row2Property = DependencyProperty.Register("Row2", typeof(Point4D), typeof(BackgroundColorEffect), new UIPropertyMetadata(new Point4D(0, 0, 1, 0), PixelShaderConstantCallback(3)));
        public Brush Input { get { return (Brush)GetValue(InputProperty); } set { SetValue(InputProperty, value); } }

        internal BackgroundColorEffect()
        {
            PixelShader = Shader; UpdateShaderValue(InputProperty); UpdateShaderValue(LevelsProperty); UpdateShaderValue(Row0Property); UpdateShaderValue(Row1Property); UpdateShaderValue(Row2Property);
        }

        private static PixelShader LoadShader()
        {
            var shader = new PixelShader();
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("BackgroundAdjust.ps")) {
                if (stream == null) throw new InvalidDataException("背景调色资源缺失。"); shader.SetStreamSource(stream);
            }
            shader.Freeze(); return shader;
        }

        internal void Configure(AppearanceOptions options)
        {
            SetValue(LevelsProperty, new Point4D((options.Brightness - 50) / 50.0, options.Contrast / 50.0, options.Filter == "Grayscale" ? 0 : options.Saturation / 50.0, 0));
            double[][] matrix = HueMatrix(options.Hue);
            double[][] filter = new[] { new[] { 1.0, 0, 0 }, new[] { 0.0, 1, 0 }, new[] { 0.0, 0, 1 } };
            if (options.Filter == "Sepia") filter = new[] { new[] { .393, .769, .189 }, new[] { .349, .686, .168 }, new[] { .272, .534, .131 } };
            if (options.Filter == "Cool") filter = new[] { new[] { .88, 0, 0 }, new[] { 0.0, 1, 0 }, new[] { 0.0, 0, 1.12 } };
            if (options.Filter == "Warm") filter = new[] { new[] { 1.12, 0, 0 }, new[] { 0.0, 1, 0 }, new[] { 0.0, 0, .86 } };
            double[][] combined = new[] { new double[3], new double[3], new double[3] };
            for (int row = 0; row < 3; row++) for (int column = 0; column < 3; column++) for (int index = 0; index < 3; index++) combined[row][column] += filter[row][index] * matrix[index][column];
            SetValue(Row0Property, new Point4D(combined[0][0], combined[0][1], combined[0][2], 0));
            SetValue(Row1Property, new Point4D(combined[1][0], combined[1][1], combined[1][2], 0));
            SetValue(Row2Property, new Point4D(combined[2][0], combined[2][1], combined[2][2], 0));
        }

        private static double[][] HueMatrix(double degrees)
        {
            double cosine = Math.Cos(degrees * Math.PI / 180), sine = Math.Sin(degrees * Math.PI / 180);
            return new[] {
                new[] { .213 + cosine * .787 - sine * .213, .715 - cosine * .715 - sine * .715, .072 - cosine * .072 + sine * .928 },
                new[] { .213 - cosine * .213 + sine * .143, .715 + cosine * .285 + sine * .140, .072 - cosine * .072 - sine * .283 },
                new[] { .213 - cosine * .213 - sine * .787, .715 - cosine * .715 + sine * .715, .072 + cosine * .928 + sine * .072 }
            };
        }
    }
}
