using PinkTara.GamingMonitor.Services;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PinkTara.GamingMonitor.Models;
using Button=System.Windows.Controls.Button;
using TextBox=System.Windows.Controls.TextBox;
using ComboBox=System.Windows.Controls.ComboBox;
using Brush=System.Windows.Media.Brush;
using Brushes=System.Windows.Media.Brushes;
using Color=System.Windows.Media.Color;
using ColorConverter=System.Windows.Media.ColorConverter;
using FontFamily=System.Windows.Media.FontFamily;
using HorizontalAlignment=System.Windows.HorizontalAlignment;
using Orientation=System.Windows.Controls.Orientation;

namespace PinkTara.GamingMonitor.Views;
public partial class MainWindow
{
    internal static FontFamily VisualFont(string name)
        => name is "Plus Jakarta Sans" or "Outfit" or "JetBrains Mono"
           ? new FontFamily(new Uri("pack://application:,,,/GamingMonitor;component/"), $"./Fonts/#{name}, Segoe UI")
           : new FontFamily("Segoe UI");
    private IndicatorId? _previewCardId;
    private void BuildAppearanceSection()
    {
        var cfg = _settings.Current;
        var theme = cfg.ActiveTheme;
        var light = theme.Mode == VisualMode.LightMinimal;
        var fg = PrimaryTextBrush();
        var muted = Ink(light ? "#4C5668" : "#96A6BA");
        var stroke = Ink(light ? "#D5D9E3" : "#25262D");
        var surface = new SolidColorBrush(PanelColor(theme));
        var field = Ink(light ? "#F1F3F8" : "#151620");
        var accent = AccentBrush();
        var accentColor = accent is SolidColorBrush one ? one.Color : Tint.Accent;
        var focus = Ink(light ? "#FCE7F3" : theme.Multicolor ? "#26222F" : "#291626");
        var titleFont = VisualFont("Outfit");

        void Commit(bool rebuild=false)
        {
            _settings.Save();
            ApplyThemeVisuals();
            SettingsUpdated?.Invoke();
            if(rebuild) RenderActiveTab();
        }
        TextBlock Text(string text,double size=14,Brush? color=null,bool bold=false) =>
            new(){Text=text,FontSize=size,Foreground=color??fg,TextWrapping=TextWrapping.Wrap,
                FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal};
        TextBlock Heading(string text,double size=22)
        {
            var t=Text(text,size,fg,true);t.FontFamily=titleFont;return t;
        }
        Border Card(UIElement child,Thickness padding,double corner=14) =>
            new(){Child=child,Padding=padding,CornerRadius=new CornerRadius(corner),Background=surface,BorderBrush=stroke,BorderThickness=new Thickness(1)};
        Button ActionButton(object label,bool selected=false,bool primary=false)
        {
            var btn = new Button { Content=label, Padding=new Thickness(12,9,12,9), MinHeight=41, HorizontalContentAlignment=HorizontalAlignment.Center,
                FontSize=13.5,FontWeight=FontWeights.SemiBold,Foreground=primary?ContrastInk(accentColor):fg,
                Background=primary?accent:selected?focus:surface,BorderBrush=selected||primary?accent:stroke,
                BorderThickness=new Thickness(1),Style=(Style)FindResource("GlassSecondaryButtonStyle") };
            return btn;
        }
        Grid Columns(params double[] widths)
        {
            var grid=new Grid();
            foreach(double w in widths)grid.ColumnDefinitions.Add(new ColumnDefinition{Width=w<0?new GridLength(-w,GridUnitType.Star):w==0?GridLength.Auto:new GridLength(w)});
            return grid;
        }
        void Place(Grid grid,UIElement child,int column){Grid.SetColumn(child,column);grid.Children.Add(child);}
        void Add(StackPanel panel,FrameworkElement child,double gap=0){child.Margin=new Thickness(0,gap,0,0);panel.Children.Add(child);}
        Button ColorTile(string label,string hex,Action<string> apply)
        {
            var row=Columns(-1,12,0);
            Place(row,new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis},0);
            Place(row,new Border{Background=Ink(hex),BorderBrush=stroke,BorderThickness=new Thickness(1),Width=37,Height=19,VerticalAlignment=VerticalAlignment.Center},2);
            var btn=ActionButton(row);
            btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            btn.ToolTip=$"{label} · {hex}";
            System.Windows.Automation.AutomationProperties.SetName(btn,label);
            btn.Click+=(_,_)=>{
                var picked=ChooseAppearanceColor(label,hex);
                if(picked is null)return;
                apply(picked); Commit(true);
            };
            return btn;
        }
        FrameworkElement Range(string label,double min,double max,double value,string unit,Action<double> change)
        {
            var stack=new StackPanel();
            var row=Columns(-1,8,0);
            Place(row,Text(label,13,muted),0);
            var number=Text("",13,fg,true); Place(row,number,2);
            var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=1,SmallChange=1,LargeChange=5,
                IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,Value=Math.Clamp(value,min,max),
                Foreground=accent,Background=Ink(light?"#D6DAE4":"#E5E5EC"),Height=25,Style=(Style)FindResource("AppearanceSlider")};
            System.Windows.Automation.AutomationProperties.SetName(slider,label);
            number.Text=$"{slider.Value:0}{unit}";
            slider.ValueChanged+=(_,e)=>{number.Text=$"{e.NewValue:0}{unit}";change(e.NewValue);QueueAppearanceSave();};
            stack.Children.Add(row);Add(stack,slider,4);return stack;
        }
        var editor=new StackPanel();
        Add(editor,Heading(L.T("◈  Editor de apariencia — PinkTara Studio")));
        Add(editor,Text(L.T("Modo visual"),13,muted),22);
        var modes=Columns(-1,8,-1,8,-1);
        var allModes=new[]{(VisualMode.LiquidGlass,L.T("Cristal Liquid Glass")),(VisualMode.ObsidianDark,L.T("Oscuro Obsidiana")),(VisualMode.LightMinimal,L.T("Tema Claro"))};
        for(int i=0;i<allModes.Length;i++)
        {
            var (mode,label)=allModes[i];
            var b=ActionButton(label,theme.Mode==mode);
            b.Click+=(_,_)=>{
                if(theme.Mode==mode)return;
                theme.Mode=mode;
                (theme.BackgroundHex,theme.SurfaceHex)=mode switch{
                    VisualMode.LightMinimal=>("#F3F5F8","#FFFFFF"),VisualMode.ObsidianDark=>("#08080A","#0E0F14"),_=>("#09090B","#12131A")};
                Commit(true);
            };
            Place(modes,b,i*2);
        }
        Add(editor,modes,8);
        var palette=Columns(-1,10,-1,10,-1);
        Place(palette,ColorTile(L.T("Rosa / Acento"),theme.PrimaryAccentHex,v=>{theme.PrimaryAccentHex=v;theme.Multicolor=false;}),0);
        Place(palette,ColorTile(L.T("Fondo base"),theme.BackgroundHex,v=>theme.BackgroundHex=v),2);
        Place(palette,ColorTile(L.T("Superficie panel"),theme.SurfaceHex,v=>theme.SurfaceHex=v),4);
        Add(editor,palette,17);


        var sample=new Border{BorderBrush=stroke,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),
            Padding=new Thickness(9,3,9,3),MinHeight=36};
        string glassHint=theme.Mode!=VisualMode.LiquidGlass?L.T("La opacidad se aplica al elegir Cristal Liquid Glass."):
            theme.BorderlessWhiteIcons?L.T("La barra está sin bordes: su fondo sigue transparente."):L.T("Vista previa del fondo y de los tamaños de la barra.");
        void UpdateSample()
        {
            sample.Background=theme.Mode==VisualMode.LiquidGlass?new SolidColorBrush(PanelColor(theme)):surface;
            Brush readingInk=light?Ink("#231C27"):Brushes.White;
            var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            var icon=TaskbarStripWindow.BuildMinimalVectorIcon(IndicatorId.CpuUsage,theme.IconSizePx,readingInk);
            var glyph=TaskbarStripWindow.BuildLabeledGlyph(IndicatorId.CpuUsage,icon,readingInk,true,theme.FontSizePx);
            glyph.Margin=new Thickness(0,0,6,0);
            row.Children.Add(glyph);
            row.Children.Add(new TextBlock{Text="42%",FontFamily=VisualFont(theme.FontFamily),FontSize=theme.FontSizePx,Foreground=readingInk,VerticalAlignment=VerticalAlignment.Center});
            sample.Child=row;
        }
        var adjustments=Columns(-1,17,-1);
        var fonts=new StackPanel();Add(fonts,Text(L.T("Tipografía principal"),13,muted));
        var combo=new ComboBox{Style=(Style)FindResource("WidgetModeCombo"),Height=35,FontSize=14,
            ItemsSource=new[]{"Plus Jakarta Sans","Outfit","JetBrains Mono","Segoe UI"},SelectedItem=theme.FontFamily};
        if(combo.SelectedIndex<0)combo.SelectedItem="Segoe UI";
        combo.SelectionChanged+=(_,_)=>{if(combo.SelectedItem is string name){theme.FontFamily=name;UpdateSample();Commit();}};
        Add(fonts,combo,5);Place(adjustments,fonts,0);
        Place(adjustments,Range(L.T("Opacidad Liquid Glass"),35,100,theme.GlassOpacity*100,"%",v=>{
            theme.GlassOpacity=v/100;surface.Color=PanelColor(theme);ApplyThemeVisuals();UpdateSample();SettingsUpdated?.Invoke();
        }),2);
        Add(editor,adjustments,19);
        var sizes=Columns(-1,17,-1);
        Place(sizes,Range(L.T("Tamaño de texto (barra y widget)"),9,15,theme.FontSizePx," px",v=>{
            theme.FontSizePx=v;UpdateSample();SettingsUpdated?.Invoke();
        }),0);
        Place(sizes,Range(L.T("Tamaño de iconos"),12,22,theme.IconSizePx," px",v=>{
            theme.IconSizePx=v;UpdateSample();SettingsUpdated?.Invoke();
        }),2);
        Add(editor,sizes,16);
        var demo=Columns(0,12,-1);
        UpdateSample();Place(demo,sample,0);Place(demo,Text(L.T("Vista previa · ")+glassHint,11.5,muted),2);Add(editor,demo,12);


        var profiles=new StackPanel();
        Add(profiles,Heading(L.T("Perfiles visuales guardados"),20));
        Add(profiles,Text(L.T("Guarda el tema, la tipografía, los tamaños y los colores para volver a ellos al instante."),13,muted),12);
        var form=Columns(-1,8,0);
        var nameBox=new TextBox{MaxLength=45,FontSize=14,MinHeight=36,VerticalContentAlignment=VerticalAlignment.Center,
            Padding=new Thickness(9,4,9,4),Background=field,Foreground=fg,CaretBrush=fg,BorderBrush=stroke,
            ToolTip=L.T("Nombre del perfil")};
        System.Windows.Automation.AutomationProperties.SetName(nameBox,L.T("Nombre del perfil"));
        var nameField=new Grid();
        nameField.Children.Add(nameBox);
        var hint=Text(L.T("Nombre del perfil…"),13,muted);hint.Margin=new Thickness(10,0,0,0);hint.VerticalAlignment=VerticalAlignment.Center;hint.IsHitTestVisible=false;
        nameField.Children.Add(hint);nameBox.TextChanged+=(_,_)=>hint.Visibility=nameBox.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        Place(form,nameField,0);
        var save=ActionButton(L.T("+  Guardar perfil"),primary:true);Place(form,save,2);
        var feedback=Text("",12,muted);
        void SaveProfile()
        {
            var name=nameBox.Text.Trim();
            if(name.Length==0){feedback.Text=L.T("Escribe un nombre para tu perfil.");nameBox.Focus();return;}
            if(cfg.SavedProfiles.Any(p=>string.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase))){
                feedback.Text=L.T("Ya existe un perfil con ese nombre.");nameBox.Focus();return;}
            cfg.SavedProfiles.Add(theme.Copy(name));Commit(true);
        }
        save.Click+=(_,_)=>SaveProfile();
        nameBox.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){SaveProfile();e.Handled=true;}};
        Add(profiles,form,13);Add(profiles,feedback,2);
        foreach(var profile in cfg.SavedProfiles.ToArray())
        {
            var row=Columns(18,9,-1,8,0);
            Place(row,new Border{Width=15,Height=15,CornerRadius=new CornerRadius(8),Background=profile.Multicolor?Tint.Rainbow:Ink(profile.PrimaryAccentHex)},0);
            var words=new StackPanel();words.Children.Add(Text(profile.Name,15,fg,true));
            words.Children.Add(Text($"{allModes.FirstOrDefault(x=>x.Item1==profile.Mode).Item2} · {profile.FontFamily}",11.5,muted));
            Place(row,words,2);
            var apply=ActionButton(row);apply.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            apply.Click+=(_,_)=>{var keepBorders=cfg.ActiveTheme.BorderlessWhiteIcons;cfg.ActiveTheme=profile.Copy();cfg.ActiveTheme.BorderlessWhiteIcons=keepBorders;Commit(true);};
            var remove=ActionButton(new TextBlock{Text="\uE74D",FontFamily=new FontFamily("Segoe MDL2 Assets"),Foreground=muted});
            remove.ToolTip=L.F($"Eliminar perfil «{profile.Name}»");
            System.Windows.Automation.AutomationProperties.SetName(remove,L.F($"Eliminar perfil {profile.Name}"));
            remove.Click+=(_,_)=>{cfg.SavedProfiles.Remove(profile);Commit(true);};
            var profileRow=Columns(-1,5,0);Place(profileRow,apply,0);Place(profileRow,remove,2);
            Add(profiles,profileRow,7);
        }

        var editorCard=Card(editor,new Thickness(22,21,22,21),17);
        var profileCard=Card(profiles,new Thickness(22,21,22,21),17);
        var top=new Grid();
        top.ColumnDefinitions.Add(new(){Width=new GridLength(1.42,GridUnitType.Star)});
        top.ColumnDefinitions.Add(new(){Width=new GridLength(16)});
        top.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
        top.RowDefinitions.Add(new(){Height=GridLength.Auto});
        top.RowDefinitions.Add(new(){Height=GridLength.Auto});
        top.Children.Add(editorCard);top.Children.Add(profileCard);
        void Reflow(double width){
            bool wide=width>=900;
            top.ColumnDefinitions[1].Width=new GridLength(wide?16:0);
            top.ColumnDefinitions[2].Width=wide?new GridLength(1,GridUnitType.Star):new GridLength(0);
            Grid.SetColumn(profileCard,wide?2:0);Grid.SetRow(profileCard,wide?0:1);
            profileCard.Margin=new Thickness(0,wide?0:14,0,0);
        }
        Reflow(ContentHost.ActualWidth);top.SizeChanged+=(_,e)=>Reflow(e.NewSize.Width);
        ContentHost.Children.Add(top);

        var labels=new Dictionary<IndicatorId,string>{
            [IndicatorId.CpuTemp]=L.T("Temperatura CPU"),[IndicatorId.CpuUsage]=L.T("Uso CPU"),
            [IndicatorId.GpuTemp]=L.T("Temperatura GPU"),[IndicatorId.GpuUsage]=L.T("Uso GPU"),
            [IndicatorId.RamUsage]=L.T("Uso RAM"),[IndicatorId.VramUsage]=L.T("Uso VRAM"),
            [IndicatorId.HeadsetBattery]=L.T("Batería auriculares"),[IndicatorId.XboxBattery]=L.T("Batería mando Xbox"),
            [IndicatorId.DualSenseBattery]=L.T("Batería mando PlayStation"),[IndicatorId.MouseBattery]=L.T("Batería ratón"),[IndicatorId.OtherWirelessBattery]=L.T("Teclado y otros"),[IndicatorId.PowerTimer]=L.T("Apagado del PC"),[IndicatorId.GameMode]=L.T("Modo Juego")};

        var cards=new StackPanel();
        Add(cards,Heading(L.T("Fondo de las tarjetas"),20));
        Add(cards,Text(L.T("Elige un color para el fondo que aparece al pasar el ratón. Puedes cambiar todas las tarjetas o personalizarlas una a una."),13,muted),7);
        var select=new ComboBox{Style=(Style)FindResource("WidgetModeCombo"),Height=38,FontSize=13.5};
        System.Windows.Automation.AutomationProperties.SetName(select,L.T("Tarjeta para personalizar"));
        select.Items.Add(new ComboBoxItem{Content=L.T("Todas las tarjetas")});
        foreach(var metric in cfg.Indicators.OrderBy(x=>(int)x.Id))
            select.Items.Add(new ComboBoxItem{Content=labels.GetValueOrDefault(metric.Id,ConnectionSnapshot.Title(metric.Id)),Tag=metric.Id});
        select.SelectedItem=select.Items.Cast<ComboBoxItem>().FirstOrDefault(x=>Equals(x.Tag,_previewCardId))??select.Items[0];
        var picker=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var restore=ActionButton(L.T("Usar color general"));
        System.Windows.Automation.AutomationProperties.SetName(restore,L.T("Usar color general en esta tarjeta"));
        void PaintCardSelector()
        {
            _previewCardId=(select.SelectedItem as ComboBoxItem)?.Tag as IndicatorId?;
            var color=_previewCardId is IndicatorId id?theme.HoverCardColor(id):theme.HoverCardBackgroundHex;
            picker.Content=ColorTile(L.T("Color de fondo"),color,v=>{
                if(_previewCardId is IndicatorId selected)theme.HoverCardColors[selected]=v;
                else theme.HoverCardBackgroundHex=v;
            });
            restore.IsEnabled=_previewCardId is IndicatorId key && theme.HoverCardColors.ContainsKey(key);
        }
        PaintCardSelector();
        select.SelectionChanged+=(_,_)=>PaintCardSelector();
        restore.Click+=(_,_)=>{if(_previewCardId is IndicatorId chosen){theme.HoverCardColors.Remove(chosen);Commit(true);}};
        var cardRow=Columns(-1,10,-1,10,0);
        Place(cardRow,select,0);Place(cardRow,picker,2);Place(cardRow,restore,4);Add(cards,cardRow,12);
        var hoverPanel=Card(cards,new Thickness(22,18,22,18),17);
        hoverPanel.Margin=new Thickness(0,16,0,0);ContentHost.Children.Add(hoverPanel);
        var lower=new StackPanel();
        Add(lower,Heading(L.T("Color individual de cada indicador"),20));
        var tiles=new UniformGrid{Columns=4};
        foreach(var conf in cfg.Indicators.OrderBy(x=>(int)x.Id))
        {
            var color=theme.IndicatorColor(conf.Id,conf.AccentHex);
            var tile=ColorTile(labels.GetValueOrDefault(conf.Id,ConnectionSnapshot.Title(conf.Id)),color,v=>theme.IndicatorColors[conf.Id]=v);
            tile.Margin=new Thickness(0,0,9,9);tiles.Children.Add(tile);
        }
        tiles.SizeChanged+=(_,e)=>{var cols=e.NewSize.Width<520?2:e.NewSize.Width<760?3:4;if(tiles.Columns!=cols)tiles.Columns=cols;};
        Add(lower,tiles,17);
        var colorCard=Card(lower,new Thickness(22,20,13,12),17);
        colorCard.Margin=new Thickness(0,16,0,0);
        ContentHost.Children.Add(colorCard);
    }

    private System.Windows.Threading.DispatcherTimer? _appearanceSaveTimer;
    private void QueueAppearanceSave()
    {
        if(_appearanceSaveTimer is null)
        {
            _appearanceSaveTimer=new(){Interval=TimeSpan.FromMilliseconds(240)};
            _appearanceSaveTimer.Tick+=(_,_)=>{_appearanceSaveTimer.Stop();_settings.Save();};
        }
        _appearanceSaveTimer.Stop();_appearanceSaveTimer.Start();
    }
    private static Color PanelColor(ThemeProfile theme)
    {
        var c=(Color)ColorConverter.ConvertFromString(theme.SurfaceHex);
        return theme.Mode==VisualMode.LiquidGlass
            ? Color.FromArgb((byte)Math.Clamp(Math.Round(theme.GlassOpacity*255),0,255),c.R,c.G,c.B)
            : c;
    }
    private static Brush ContrastInk(Color c) => (c.R*299+c.G*587+c.B*114)>146000 ? Ink("#17121B") : Brushes.White;
    internal Func<string,string,string?>? AppearanceColorPickerForTest { get; set; }
    private string? ChooseAppearanceColor(string label,string hex)
    {
        if(AppearanceColorPickerForTest is not null)return AppearanceColorPickerForTest(label,hex);
        var c=(Color)ColorConverter.ConvertFromString(hex);
        using var picker=new System.Windows.Forms.ColorDialog{
            FullOpen=true,Color=System.Drawing.Color.FromArgb(c.R,c.G,c.B),SolidColorOnly=true};
        var owner=new System.Windows.Forms.NativeWindow();
        owner.AssignHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        try{
            if(picker.ShowDialog(owner)!=System.Windows.Forms.DialogResult.OK)return null;
            return $"#{picker.Color.R:X2}{picker.Color.G:X2}{picker.Color.B:X2}";
        }finally{owner.ReleaseHandle();}
    }
}
