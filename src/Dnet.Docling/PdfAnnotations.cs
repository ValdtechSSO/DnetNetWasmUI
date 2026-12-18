using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    private Dict? acroForm;
    private int widgetBudget = 1_000_000;

    // Paint static screen appearances after the page, without adding form
    // values to extracted paragraphs or running any annotation actions.
    private void PaintAnnotations(List<object> annotations,PdfMatrix initial,double height,PagePaint painting,
        List<DocumentShape> shapes,Action<Dict,PdfMatrix,PdfText.TextState> draw,Func<PdfText.TextState,PdfText> writer)
    {
        if (annotations.Count > 10000) throw new InvalidDataException("Too many annotations.");
        BindDisplayValues(annotations);
        foreach (var item in annotations)
        {
            try { PaintOne(item); }
            catch (Exception e) when (CanIsolate(e)) { Omit("annotation.omitted",item); }
        }

        void PaintOne(object item)
        {
            if (Optional(item) is not Dict a)
            {
                report?.Invoke("annotation.omitted",item is Reference reference ? reference.Id : 0);
                return;
            }
            if (PasswordField(a)) return;
            if (Bounds(Optional(a.Get("/Rect"))) is not { } rect)
            {
                report?.Invoke("annotation.bounds",item is Reference reference ? reference.Id : 0);
                return;
            }
            if (int.TryParse(Optional(a.Get("/F")) as string,out int flags) && (flags & 35) != 0) return;
            object? Field(string key)
            {
                Dict? field = a;
                for (int i = 0; i < 32 && field != null; i++, field = Optional(field.Get("/Parent")) as Dict)
                    if (Optional(field.Get(key)) is { } value) return value;
                return null;
            }
            var value = Field("/V") ?? Field("/DV");
            var type = Field("/FT") as string;
            bool edited = false;
            if (changed.Count > 0)
            {
                Dict? owner = a;
                for (int i = 0; i < 32 && owner != null; i++,owner = Optional(owner.Get("/Parent")) as Dict)
                    if (changed.Contains(owner)) { edited = true; break; }
            }
            bool regenerate = a.Get("/Subtype") is "/Widget" && type is "/Tx" or "/Ch" &&
                (edited || Optional(acroForm?.Get("/NeedAppearances")) is "true") && value != null;
            var selected = Optional(a.Get("/AS")) as string ?? value as string;
            if (edited && type == "/Btn" && value is string on)
            {
                var ap = Optional(a.Get("/AP")) as Dict;
                selected = Optional(ap?.Get("/N")) is Dict variants && !variants.ContainsKey(on) ? "/Off" : on;
            }
            var state = new PdfText.TextState { Artifact = true };
            if (Optional(a.Get("/CA")) is string alpha)
                state.FillAlpha = state.StrokeAlpha = Math.Clamp(PdfText.Number(alpha),0,1);
            if (!regenerate && Optional(a.Get("/AP")) is Dict appearances && Optional(appearances.Get("/N")) is Dict normal)
            {
                var obj = normal.Offset != 0 ? normal : Optional(normal.Get(selected ?? "/Off")) as Dict;
                obj ??= Optional(normal.Get("/Off")) as Dict;
                if (obj == null && selected == "/Off") return;
                if (obj is { Offset: > 0 } && Bounds(Optional(obj.Get("/BBox"))) is { } box)
                {
                    var m = PdfMatrix.Identity;
                    if (Optional(obj.Get("/Matrix")) is List<object> { Count: 6 } matrix)
                    {
                        double At(int i) => PdfText.Number(Optional(matrix[i]) as string);
                        m = new(At(0),At(1),At(2),At(3),At(4),At(5));
                    }
                    var points = new[] { m.Shift(box.Left,box.Bottom),m.Shift(box.Right,box.Bottom),
                        m.Shift(box.Right,box.Top),m.Shift(box.Left,box.Top) };
                    double x = points.Min(p => p.E), y = points.Min(p => p.F);
                    double sx = (rect.Right-rect.Left)/(points.Max(p => p.E)-x);
                    double sy = (rect.Top-rect.Bottom)/(points.Max(p => p.F)-y);
                    var fit = initial.Shift(rect.Left,rect.Bottom).Apply(new(sx,0,0,sy,0,0)).Shift(-x,-y);
                    if (double.IsFinite(fit.A+fit.D+fit.E+fit.F)) draw(obj,fit,state);
                    return;
                }
            }

            var start = initial.Shift(rect.Left,rect.Top);
            var end = initial.Shift(rect.Right,rect.Bottom);
            double left = start.E, top = height-start.F, right = end.E, bottom = height-end.F;
            if (!double.IsFinite(left+top+right+bottom)) return;
            int rgb = AnnotationColor(Optional(a.Get("/C"))) ?? 0;
            void Line(double x,double y,double u,double v) =>
                shapes.Add(new(x,y,u,v,rgb,initial.A,false) { Paint = painting.Next(state,true) });
            switch (a.Get("/Subtype"))
            {
                case "/Highlight":
                    state.Mode = "Multiply";
                    shapes.Add(new(left,top,right,bottom,a.Get("/C") == null ? 0xffff00 : rgb,0,true)
                        { Paint = painting.Next(state) });
                    break;
                case "/Underline": Line(left,bottom,right,bottom); break;
                case "/StrikeOut": Line(left,(top+bottom)/2,right,(top+bottom)/2); break;
                case "/Square":
                    Line(left,top,right,top);
                    Line(right,top,right,bottom);
                    Line(right,bottom,left,bottom);
                    Line(left,bottom,left,top);
                    break;
                case "/Widget":
                    PaintWidget(a,new(left,top,right,bottom),initial.A,Field,type,value,selected,
                        state,painting,shapes,writer);
                    break;
            }
        }
    }

    internal static int? AnnotationColor(object? input)
    {
        if (input is not List<object> colors || colors.Count is not (1 or 3 or 4)) return null;
        int C(int i) => (int)Math.Round(255*Math.Clamp(PdfText.Number(colors[i] as string),0,1));
        return colors.Count switch
        {
            1 => C(0)*0x10101, 3 => (C(0)<<16)|(C(1)<<8)|C(2),
            _ => PdfColorSpace.Cmyk.Pack(C(0),C(1),C(2),C(3))
        };
    }
}
