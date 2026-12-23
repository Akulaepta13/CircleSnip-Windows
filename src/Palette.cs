using System.Windows;
using System.Windows.Media;

sealed partial class Motion {
    static LinearGradientBrush Palette(Window host,bool light,bool high){
        string[] keys={"InkColor","Soft","Separator","Panel","Highlight","Selected","Inverse"};
        string[] palette=light
            ?new[]{"#13233B","#556682","#39203252","#F7FAFF","#201A3A6A","#1C3154","#FFFFFF"}
            :new[]{"White","#BBC8DE","#45FFFFFF","#172034","#26FFFFFF","#FBFCFF","#19223B"};
        var converter=new BrushConverter();
        var system=new[]{SystemColors.WindowTextBrush,SystemColors.WindowTextBrush,SystemColors.WindowTextBrush,SystemColors.WindowBrush,
            SystemColors.ControlBrush,SystemColors.HighlightBrush,SystemColors.HighlightTextBrush};
        for(int i=0;i<keys.Length;i++)host.Resources[keys[i]]=high?system[i]:converter.ConvertFromString(palette[i]);
        var glass=((LinearGradientBrush)host.FindResource("Glass")).Clone();
        string[] colors=light?new[]{"#FFFDFEFF","#FBEDF5FF","#FAE3EDFC"}:new[]{"#ED293550","#F11B253D","#F2131B30"};
        for(int i=0;i<3;i++)glass.GradientStops[i].Color=high?SystemColors.WindowColor:(Color)ColorConverter.ConvertFromString(colors[i]);
        host.Resources["Glass"]=glass;
        return glass;
    }
}
