using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Markup;

namespace RainStrap
{
    internal static class PanelTheme
    {
        public static void Install(ResourceDictionary resources)
        {
            string markup = Markup;
            resources["ControlRadius"] = new CornerRadius(14);
            resources["PanelPrimary"] = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(91, 129, 211));
            resources["PanelButtonInk"] = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(36, 52, 77));
            markup = markup.Replace("CornerRadius='14'", "CornerRadius='{DynamicResource ControlRadius}'");
            var colors = new Dictionary<string, string> {
                { "#BFFFFFFF", "PanelButton" }, { "#D9E5F5", "PanelLine" },
                { "#7B8CA5", "PanelMuted" }, { "#75FFFFFF", "PanelHover" }, { "#3D587E", "PanelInk" },
                { "#DFFFFFFF", "PanelSelected" }, { "#DCE6F4", "PanelLine" }, { "#4C79CD", "PanelInk" },
                { "#E8FFFFFF", "PanelInput" }, { "#C4D6F1", "PanelAccent" }, { "#7C9FE2", "PanelAccent" },
                { "#EDF4FF", "PanelHover" }, { "#E6EFFD", "PanelSelected" }, { "#4A74BB", "PanelInk" },
                { "#8194B2", "PanelMuted" }, { "#FAFCFF", "PanelPopup" }, { "#D7E3F3", "PanelLine" },
                { "#426FBC", "PanelInk" }, { "#D4DFEE", "PanelLine" }, { "#A7BCD9", "PanelMuted" }
            };
            foreach (var entry in colors) markup = markup.Replace("'" + entry.Key + "'", "'{DynamicResource " + entry.Value + "}'");
            markup = markup.Replace("{StaticResource PanelInk}", "{DynamicResource PanelInk}")
                .Replace("{StaticResource PanelLine}", "{DynamicResource PanelLine}")
                .Replace("Property='Background' Value='White'", "Property='Background' Value='{DynamicResource PanelInput}'")
                .Replace("Property='Foreground' Value='White'", "Property='Foreground' Value='{DynamicResource PanelAccentInk}'");
            var theme = (ResourceDictionary)XamlReader.Parse(markup);
            resources.MergedDictionaries.Add(theme);
            var scrolling = new Style(typeof(System.Windows.Controls.ScrollViewer));
            scrolling.Setters.Add(new Setter(System.Windows.Controls.Control.FocusVisualStyleProperty, null));
            scrolling.Setters.Add(new EventSetter(FrameworkElement.LoadedEvent, new RoutedEventHandler(delegate(object sender, RoutedEventArgs args) { SmoothScroll.Attach((FrameworkElement)sender); })));
            resources[typeof(System.Windows.Controls.ScrollViewer)] = scrolling;
        }

        private const string Markup = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
    <SolidColorBrush x:Key='PanelInk' Color='#243550'/>
    <SolidColorBrush x:Key='PanelMuted' Color='#7A8CA7'/>
    <SolidColorBrush x:Key='PanelAccent' Color='#5685DB'/>
    <SolidColorBrush x:Key='PanelLine' Color='#DCE7F5'/>
    <SolidColorBrush x:Key='PanelNavActive' Color='#C4D5F2'/>

    <Style TargetType='{x:Type Slider}'>
        <Setter Property='Background' Value='{DynamicResource PanelLine}'/>
        <Setter Property='IsMoveToPointEnabled' Value='True'/>
        <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
        <Setter Property='Template'><Setter.Value>
            <ControlTemplate TargetType='{x:Type Slider}'>
                <Grid Margin='7,0'>
                    <Border Height='4' CornerRadius='2' Background='{TemplateBinding Background}' VerticalAlignment='Center'/>
                    <Track x:Name='PART_Track'>
                        <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge'>
                            <RepeatButton.Template><ControlTemplate TargetType='{x:Type RepeatButton}'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
                        </RepeatButton></Track.DecreaseRepeatButton>
                        <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge'>
                            <RepeatButton.Template><ControlTemplate TargetType='{x:Type RepeatButton}'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
                        </RepeatButton></Track.IncreaseRepeatButton>
                        <Track.Thumb><Thumb Width='15' Height='15' Cursor='Hand'>
                            <Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'>
                                <Border Background='{DynamicResource PanelPrimary}' BorderBrush='{DynamicResource PanelPopup}' BorderThickness='2' CornerRadius='8'/>
                            </ControlTemplate></Thumb.Template>
                        </Thumb></Track.Thumb>
                    </Track>
                </Grid>
                <ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger></ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value></Setter>
    </Style>

    <Style TargetType='{x:Type Expander}'>
        <Setter Property='Foreground' Value='{DynamicResource PanelInk}'/>
        <Setter Property='Template'><Setter.Value>
            <ControlTemplate TargetType='{x:Type Expander}'>
                <StackPanel>
                    <ToggleButton x:Name='HeaderToggle' IsChecked='{Binding IsExpanded, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'
                                  Content='{TemplateBinding Header}' Foreground='{TemplateBinding Foreground}' MinHeight='28' Cursor='Hand' FocusVisualStyle='{x:Null}'>
                        <ToggleButton.Template><ControlTemplate TargetType='{x:Type ToggleButton}'>
                            <Grid Background='Transparent'>
                                <Grid.ColumnDefinitions><ColumnDefinition Width='24'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
                                <Path x:Name='Arrow' Data='M 0 0 L 4 4 L 0 8' Stroke='{TemplateBinding Foreground}' StrokeThickness='1.5'
                                      HorizontalAlignment='Left' VerticalAlignment='Center' RenderTransformOrigin='.5,.5'>
                                    <Path.RenderTransform><RotateTransform Angle='0'/></Path.RenderTransform>
                                </Path>
                                <ContentPresenter Grid.Column='1' VerticalAlignment='Center' TextElement.Foreground='{TemplateBinding Foreground}'/>
                            </Grid>
                            <ControlTemplate.Triggers>
                                <Trigger Property='IsChecked' Value='True'><Setter TargetName='Arrow' Property='RenderTransform'><Setter.Value><RotateTransform Angle='90'/></Setter.Value></Setter></Trigger>
                                <Trigger Property='IsMouseOver' Value='True'><Setter Property='Opacity' Value='.75'/></Trigger>
                            </ControlTemplate.Triggers>
                        </ControlTemplate></ToggleButton.Template>
                    </ToggleButton>
                    <ContentPresenter x:Name='ExpandedContent' ContentSource='Content' Visibility='Collapsed' Margin='0,14,0,0'/>
                </StackPanel>
                <ControlTemplate.Triggers><Trigger Property='IsExpanded' Value='True'><Setter TargetName='ExpandedContent' Property='Visibility' Value='Visible'/></Trigger></ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value></Setter>
    </Style>

    <Style x:Key='QuietButton' TargetType='{x:Type Button}'>
        <Setter Property='Foreground' Value='{DynamicResource PanelButtonInk}'/>
        <Setter Property='Background' Value='#BFFFFFFF'/>
        <Setter Property='BorderBrush' Value='#D9E5F5'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='Padding' Value='18,10'/>
        <Setter Property='MinHeight' Value='42'/>
        <Setter Property='FontSize' Value='13'/>
        <Setter Property='FontWeight' Value='Medium'/>
        <Setter Property='HorizontalContentAlignment' Value='Center'/>
        <Setter Property='VerticalContentAlignment' Value='Center'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='{x:Type Button}'>
                    <Border x:Name='Surface' Background='{TemplateBinding Background}'
                            BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'
                            CornerRadius='14' Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>
                        <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'
                                          VerticalAlignment='{TemplateBinding VerticalContentAlignment}'
                                          RecognizesAccessKey='True'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='Surface' Property='Opacity' Value='0.87'/>
                            <Trigger.EnterActions><BeginStoryboard><Storyboard>
                                <DoubleAnimation Storyboard.TargetName='Surface' Storyboard.TargetProperty='Opacity' To='0.87' Duration='0:0:0.10' FillBehavior='Stop'/>
                            </Storyboard></BeginStoryboard></Trigger.EnterActions>
                            <Trigger.ExitActions><BeginStoryboard><Storyboard>
                                <DoubleAnimation Storyboard.TargetName='Surface' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:0.10' FillBehavior='Stop'/>
                            </Storyboard></BeginStoryboard></Trigger.ExitActions>
                        </Trigger>
                        <Trigger Property='IsPressed' Value='True'>
                            <Setter TargetName='Surface' Property='Opacity' Value='0.68'/>
                        </Trigger>
                        <Trigger Property='IsKeyboardFocused' Value='True'>
                            <Setter TargetName='Surface' Property='BorderBrush' Value='#6D94DC'/>
                            <Setter TargetName='Surface' Property='BorderThickness' Value='2'/>
                        </Trigger>
                        <Trigger Property='IsEnabled' Value='False'>
                            <Setter Property='Opacity' Value='0.43'/>
                            <Setter Property='Cursor' Value='Arrow'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
    <Style x:Key='PrimaryButton' TargetType='{x:Type Button}' BasedOn='{StaticResource QuietButton}'>
        <Setter Property='Foreground' Value='{DynamicResource PanelAccentInk}'/>
        <Setter Property='BorderBrush' Value='{DynamicResource PanelPrimary}'/>
        <Setter Property='FontWeight' Value='SemiBold'/>
        <Setter Property='Background' Value='{DynamicResource PanelPrimary}'/>
    </Style>
    <Style TargetType='{x:Type Button}' BasedOn='{StaticResource QuietButton}'/>

    <Style x:Key='AccountCheck' TargetType='{x:Type CheckBox}'>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
        <Setter Property='Template'><Setter.Value>
            <ControlTemplate TargetType='{x:Type CheckBox}'>
                <Grid Width='34' Height='36' Background='Transparent' SnapsToDevicePixels='True'>
                    <Border x:Name='Box' Width='19' Height='19' CornerRadius='5' BorderThickness='1'
                            BorderBrush='{DynamicResource PanelMuted}' Background='{DynamicResource PanelButton}'>
                        <Path x:Name='Tick' Width='11' Height='8' Stretch='Uniform' Visibility='Collapsed'
                              HorizontalAlignment='Center' VerticalAlignment='Center'
                              Stroke='{DynamicResource PanelAccentInk}' StrokeThickness='1.7'
                              StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Data='M0,3 L4,7 10,0'/>
                    </Border>
                </Grid>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'>
                        <Setter TargetName='Box' Property='BorderBrush' Value='{DynamicResource PanelPrimary}'/>
                    </Trigger>
                    <Trigger Property='IsChecked' Value='True'>
                        <Setter TargetName='Box' Property='Background' Value='{DynamicResource PanelPrimary}'/>
                        <Setter TargetName='Box' Property='BorderBrush' Value='{DynamicResource PanelPrimary}'/>
                        <Setter TargetName='Tick' Property='Visibility' Value='Visible'/>
                    </Trigger>
                    <Trigger Property='IsKeyboardFocused' Value='True'>
                        <Setter TargetName='Box' Property='BorderThickness' Value='2'/>
                        <Setter TargetName='Box' Property='BorderBrush' Value='{DynamicResource PanelInk}'/>
                    </Trigger>
                    <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.5'/></Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value></Setter>
    </Style>

    <Style x:Key='NavRadio' TargetType='{x:Type RadioButton}'>
        <Setter Property='Foreground' Value='{DynamicResource PanelMuted}'/>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='Padding' Value='13,5,7,5'/>
        <Setter Property='Margin' Value='0,0,0,2'/>
        <Setter Property='MinHeight' Value='29'/>
        <Setter Property='FontSize' Value='13'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
        <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
        <Setter Property='VerticalContentAlignment' Value='Center'/>
        <Setter Property='Template'>
            <Setter.Value><ControlTemplate TargetType='{x:Type RadioButton}'>
                <Grid Background='Transparent' SnapsToDevicePixels='True'>
                    <Border x:Name='HoverSurface' CornerRadius='7' Background='{TemplateBinding Background}' IsHitTestVisible='False'/>
                    <Border x:Name='SelectionSurface' CornerRadius='7' Background='{DynamicResource PanelNavActive}'
                            Opacity='0' IsHitTestVisible='False'>
                        <Border.RenderTransform><TranslateTransform/></Border.RenderTransform>
                    </Border>
                    <Border x:Name='FocusSurface' BorderBrush='Transparent'
                            BorderThickness='1' CornerRadius='7' Padding='{TemplateBinding Padding}'>
                        <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'
                                          VerticalAlignment='{TemplateBinding VerticalContentAlignment}' RecognizesAccessKey='True'/>
                    </Border>
                </Grid>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'>
                        <Setter TargetName='HoverSurface' Property='Background' Value='{DynamicResource PanelHover}'/>
                        <Setter Property='Foreground' Value='#3D587E'/>
                    </Trigger>
                    <Trigger Property='IsChecked' Value='True'>
                        <Setter TargetName='SelectionSurface' Property='Opacity' Value='1'/>
                        <Setter Property='Foreground' Value='{DynamicResource PanelInk}'/>
                        <Setter Property='FontWeight' Value='SemiBold'/>
                    </Trigger>
                    <Trigger Property='IsKeyboardFocused' Value='True'>
                        <Setter TargetName='FocusSurface' Property='BorderBrush' Value='{DynamicResource PanelAccent}'/>
                    </Trigger>
                    <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.43'/></Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate></Setter.Value>
        </Setter>
    </Style>

    <Style x:Key='SectionJump' TargetType='{x:Type Button}'>
        <Setter Property='Foreground' Value='{DynamicResource PanelInk}'/>
        <Setter Property='FontSize' Value='12'/>
        <Setter Property='Padding' Value='11,0'/>
        <Setter Property='MinHeight' Value='30'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
        <Setter Property='Template'><Setter.Value>
            <ControlTemplate TargetType='{x:Type Button}'>
                <Border x:Name='Surface' CornerRadius='6' Background='Transparent' BorderBrush='Transparent'
                        BorderThickness='1' Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>
                    <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
                        <ContentPresenter RecognizesAccessKey='True' VerticalAlignment='Center'/>
                        <Path Data='M0,0 L2.5,2.5 5,0' Stroke='{DynamicResource PanelMuted}' StrokeThickness='1.15'
                              StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'
                              Margin='8,1,0,0' VerticalAlignment='Center' IsHitTestVisible='False'/>
                    </StackPanel>
                </Border>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'>
                        <Setter TargetName='Surface' Property='Background' Value='{DynamicResource PanelHover}'/>
                    </Trigger>
                    <Trigger Property='IsPressed' Value='True'>
                        <Setter TargetName='Surface' Property='Background' Value='{DynamicResource PanelNavActive}'/>
                    </Trigger>
                    <Trigger Property='IsKeyboardFocused' Value='True'>
                        <Setter TargetName='Surface' Property='BorderBrush' Value='{DynamicResource PanelAccent}'/>
                    </Trigger>
                    <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value></Setter>
    </Style>

    <Style x:Key='NavAction' TargetType='{x:Type Button}' BasedOn='{StaticResource QuietButton}'>
        <Setter Property='Foreground' Value='{DynamicResource PanelMuted}'/>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='BorderBrush' Value='Transparent'/>
        <Setter Property='Padding' Value='13,5,7,5'/>
        <Setter Property='Margin' Value='0,0,0,2'/>
        <Setter Property='MinHeight' Value='29'/>
        <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
        <Style.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
                <Setter Property='Background' Value='{DynamicResource PanelHover}'/>
                <Setter Property='Foreground' Value='{DynamicResource PanelInk}'/>
            </Trigger>
        </Style.Triggers>
    </Style>

    <Style TargetType='{x:Type TextBox}'>
        <Setter Property='Foreground' Value='{StaticResource PanelInk}'/>
        <Setter Property='Background' Value='#E8FFFFFF'/>
        <Setter Property='BorderBrush' Value='{StaticResource PanelLine}'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='Padding' Value='14,0'/>
        <Setter Property='MinHeight' Value='44'/>
        <Setter Property='VerticalContentAlignment' Value='Center'/>
        <Setter Property='FontSize' Value='13'/>
        <Setter Property='SelectionBrush' Value='#6995E5'/>
        <Setter Property='CaretBrush' Value='#426FBC'/>
        <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
        <Setter Property='Template'>
            <Setter.Value><ControlTemplate TargetType='{x:Type TextBox}'>
                <Border x:Name='Surface' CornerRadius='12' Background='{TemplateBinding Background}'
                        BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'
                        Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>
                    <ScrollViewer x:Name='PART_ContentHost' Focusable='False'/>
                </Border>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Surface' Property='BorderBrush' Value='#C4D6F1'/></Trigger>
                    <Trigger Property='IsKeyboardFocusWithin' Value='True'>
                        <Setter TargetName='Surface' Property='BorderBrush' Value='#7C9FE2'/>
                        <Setter TargetName='Surface' Property='Background' Value='White'/>
                    </Trigger>
                    <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.48'/></Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate></Setter.Value>
        </Setter>
    </Style>

    <Style TargetType='{x:Type ComboBoxItem}'>
        <Setter Property='Foreground' Value='{StaticResource PanelInk}'/>
        <Setter Property='Padding' Value='12,9'/>
        <Setter Property='Margin' Value='4,2'/>
        <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
        <Setter Property='VerticalContentAlignment' Value='Center'/>
        <Setter Property='Template'>
            <Setter.Value><ControlTemplate TargetType='{x:Type ComboBoxItem}'>
                <Border x:Name='Surface' Background='Transparent' CornerRadius='8' Padding='{TemplateBinding Padding}'>
                    <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'
                                      VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/>
                </Border>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Surface' Property='Background' Value='#EDF4FF'/></Trigger>
                    <Trigger Property='IsSelected' Value='True'>
                        <Setter TargetName='Surface' Property='Background' Value='#E6EFFD'/>
                        <Setter Property='Foreground' Value='#4A74BB'/>
                    </Trigger>
                    <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.43'/></Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate></Setter.Value>
        </Setter>
    </Style>

    <Style TargetType='{x:Type ComboBox}'>
        <Setter Property='Foreground' Value='{StaticResource PanelInk}'/>
        <Setter Property='Background' Value='#E8FFFFFF'/>
        <Setter Property='BorderBrush' Value='{StaticResource PanelLine}'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='MinHeight' Value='44'/>
        <Setter Property='Padding' Value='14,8,36,8'/>
        <Setter Property='FontSize' Value='13'/>
        <Setter Property='VerticalContentAlignment' Value='Center'/>
        <Setter Property='HorizontalContentAlignment' Value='Left'/>
        <Setter Property='ScrollViewer.CanContentScroll' Value='True'/>
        <Setter Property='ScrollViewer.HorizontalScrollBarVisibility' Value='Disabled'/>
        <Setter Property='ScrollViewer.VerticalScrollBarVisibility' Value='Auto'/>
        <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
        <Setter Property='MaxDropDownHeight' Value='280'/>
        <Setter Property='Template'>
            <Setter.Value><ControlTemplate TargetType='{x:Type ComboBox}'>
                <Grid SnapsToDevicePixels='True'>
                    <Border x:Name='Surface' CornerRadius='12' Background='{TemplateBinding Background}'
                            BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'/>
                    <ToggleButton x:Name='DropToggle' Focusable='False' ClickMode='Press' Background='Transparent'
                                  IsChecked='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'>
                        <ToggleButton.Template><ControlTemplate TargetType='{x:Type ToggleButton}'><Border Background='Transparent'/></ControlTemplate></ToggleButton.Template>
                    </ToggleButton>
                    <ContentPresenter IsHitTestVisible='False' Margin='{TemplateBinding Padding}'
                                      Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'
                                      ContentTemplateSelector='{TemplateBinding ItemTemplateSelector}'
                                      HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'
                                      VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/>
                    <Path Data='M 0 0 L 4 4 L 8 0' Stroke='#8194B2' StrokeThickness='1.5' StrokeStartLineCap='Round'
                          StrokeEndLineCap='Round' HorizontalAlignment='Right' VerticalAlignment='Center'
                          Margin='0,0,16,0' IsHitTestVisible='False'/>
                    <Popup x:Name='PART_Popup' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}'
                           AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'>
                        <Grid MinWidth='{TemplateBinding ActualWidth}' MaxHeight='{TemplateBinding MaxDropDownHeight}' Margin='0,5,0,6'>
                            <Border CornerRadius='12' Background='#FAFCFF' BorderBrush='#D7E3F3' BorderThickness='1' Padding='0,4'>
                                <ScrollViewer CanContentScroll='True' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'>
                                    <ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/>
                                </ScrollViewer>
                            </Border>
                        </Grid>
                    </Popup>
                </Grid>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Surface' Property='BorderBrush' Value='#C4D6F1'/></Trigger>
                    <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='Surface' Property='BorderBrush' Value='#7C9FE2'/></Trigger>
                    <Trigger Property='IsDropDownOpen' Value='True'>
                        <Setter TargetName='Surface' Property='BorderBrush' Value='#7C9FE2'/>
                        <Setter TargetName='Surface' Property='Background' Value='White'/>
                    </Trigger>
                    <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.48'/></Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate></Setter.Value>
        </Setter>
    </Style>

    <Style TargetType='{x:Type CheckBox}'>
        <Setter Property='Foreground' Value='{StaticResource PanelInk}'/>
        <Setter Property='FontSize' Value='13'/>
        <Setter Property='Padding' Value='0,10'/>
        <Setter Property='MinHeight' Value='42'/>
        <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
        <Setter Property='VerticalContentAlignment' Value='Center'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
        <Setter Property='Template'>
            <Setter.Value><ControlTemplate TargetType='{x:Type CheckBox}'>
                <Grid Background='Transparent' Margin='{TemplateBinding Padding}'>
                    <Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
                    <ContentPresenter Margin='0,0,14,0' VerticalAlignment='Center' RecognizesAccessKey='True'/>
                    <Border x:Name='Track' Grid.Column='1' Width='38' Height='22' CornerRadius='11' Background='#D4DFEE'
                            BorderBrush='Transparent' BorderThickness='1' VerticalAlignment='Center'>
                        <Ellipse x:Name='Thumb' Width='16' Height='16' Margin='2' Fill='White' HorizontalAlignment='Left'>
                            <Ellipse.RenderTransform><TranslateTransform X='0'/></Ellipse.RenderTransform>
                        </Ellipse>
                    </Border>
                </Grid>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsChecked' Value='True'>
                        <Setter TargetName='Track' Property='Background' Value='#6895E4'/>
                        <Setter TargetName='Thumb' Property='RenderTransform'>
                            <Setter.Value><TranslateTransform X='14'/></Setter.Value>
                        </Setter>
                        <Trigger.EnterActions><BeginStoryboard><Storyboard>
                            <DoubleAnimation Storyboard.TargetName='Thumb' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' From='0' To='14' Duration='0:0:0.14' FillBehavior='Stop'>
                                <DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction>
                            </DoubleAnimation>
                        </Storyboard></BeginStoryboard></Trigger.EnterActions>
                        <Trigger.ExitActions><BeginStoryboard><Storyboard>
                            <DoubleAnimation Storyboard.TargetName='Thumb' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' From='14' To='0' Duration='0:0:0.14' FillBehavior='Stop'>
                                <DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction>
                            </DoubleAnimation>
                        </Storyboard></BeginStoryboard></Trigger.ExitActions>
                    </Trigger>
                    <Trigger Property='IsChecked' Value='{x:Null}'>
                        <Setter TargetName='Track' Property='Background' Value='#A4BADF'/>
                        <Setter TargetName='Thumb' Property='RenderTransform'>
                            <Setter.Value><TranslateTransform X='7'/></Setter.Value>
                        </Setter>
                    </Trigger>
                    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Track' Property='Opacity' Value='0.82'/></Trigger>
                    <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Track' Property='BorderBrush' Value='#426CB8'/></Trigger>
                    <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.43'/></Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate></Setter.Value>
        </Setter>
    </Style>
    <Style x:Key='GlassScrollThumb' TargetType='{x:Type Thumb}'>
        <Setter Property='MinHeight' Value='26'/>
        <Setter Property='Background' Value='#A7BCD9'/>
        <Setter Property='Template'>
            <Setter.Value><ControlTemplate TargetType='{x:Type Thumb}'>
                <Border x:Name='Handle' Background='{TemplateBinding Background}' CornerRadius='3' Margin='3,2' Opacity='.5'/>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Handle' Property='Background' Value='{DynamicResource PanelAccent}'/><Setter TargetName='Handle' Property='Opacity' Value='.9'/></Trigger>
                    <Trigger Property='IsDragging' Value='True'><Setter TargetName='Handle' Property='Background' Value='{DynamicResource PanelAccent}'/><Setter TargetName='Handle' Property='Opacity' Value='1'/></Trigger>
                    <Trigger Property='IsEnabled' Value='False'><Setter TargetName='Handle' Property='Opacity' Value='0.35'/></Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate></Setter.Value>
        </Setter>
    </Style>
    <Style x:Key='GlassScrollPage' TargetType='{x:Type RepeatButton}'>
        <Setter Property='Focusable' Value='False'/>
        <Setter Property='IsTabStop' Value='False'/>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='Template'>
            <Setter.Value><ControlTemplate TargetType='{x:Type RepeatButton}'><Border Background='{TemplateBinding Background}'/></ControlTemplate></Setter.Value>
        </Setter>
    </Style>
    <ControlTemplate x:Key='GlassVerticalScrollBarTemplate' TargetType='{x:Type ScrollBar}'>
        <Grid Background='Transparent' SnapsToDevicePixels='True'>
            <Track x:Name='PART_Track' Orientation='Vertical' IsDirectionReversed='True'
                   Minimum='{TemplateBinding Minimum}' Maximum='{TemplateBinding Maximum}'
                   Value='{Binding Value, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'
                   ViewportSize='{TemplateBinding ViewportSize}'>
                <Track.DecreaseRepeatButton>
                    <RepeatButton Style='{StaticResource GlassScrollPage}' Command='{x:Static ScrollBar.PageUpCommand}'
                                  CommandTarget='{Binding RelativeSource={RelativeSource TemplatedParent}}'/>
                </Track.DecreaseRepeatButton>
                <Track.Thumb><Thumb Style='{StaticResource GlassScrollThumb}'/></Track.Thumb>
                <Track.IncreaseRepeatButton>
                    <RepeatButton Style='{StaticResource GlassScrollPage}' Command='{x:Static ScrollBar.PageDownCommand}'
                                  CommandTarget='{Binding RelativeSource={RelativeSource TemplatedParent}}'/>
                </Track.IncreaseRepeatButton>
            </Track>
        </Grid>
    </ControlTemplate>
    <Style TargetType='{x:Type ScrollBar}'>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='Focusable' Value='False'/>
        <Style.Triggers>
            <Trigger Property='Orientation' Value='Vertical'>
                <Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='10'/>
                <Setter Property='Template' Value='{StaticResource GlassVerticalScrollBarTemplate}'/>
            </Trigger>
            <Trigger Property='Orientation' Value='Horizontal'>
                <Setter Property='Height' Value='10'/><Setter Property='MinHeight' Value='10'/>
                <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='{x:Type ScrollBar}'>
                    <Grid Background='Transparent'><Track x:Name='PART_Track' Orientation='Horizontal' Minimum='{TemplateBinding Minimum}' Maximum='{TemplateBinding Maximum}' Value='{Binding Value, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}' ViewportSize='{TemplateBinding ViewportSize}'>
                        <Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource GlassScrollPage}' Command='{x:Static ScrollBar.PageLeftCommand}'/></Track.DecreaseRepeatButton>
                        <Track.Thumb><Thumb MinWidth='26'><Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'><Border Background='{DynamicResource PanelMuted}' Opacity='.5' Margin='2,3' CornerRadius='3'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                        <Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource GlassScrollPage}' Command='{x:Static ScrollBar.PageRightCommand}'/></Track.IncreaseRepeatButton>
                    </Track></Grid>
                </ControlTemplate></Setter.Value></Setter>
            </Trigger>
        </Style.Triggers>
    </Style>
</ResourceDictionary>";
    }
}
