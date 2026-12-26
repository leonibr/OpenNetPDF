var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorPages();
builder.Services.AddSingleton<OpenNetPdf.Samples.Web.RasterSampleAdmission>();

var app = builder.Build();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        var path = context.Context.Request.Path;
        if (path == "/fonts/abeezee-regular.ttf" || path == "/fonts/abeezee-OFL.txt")
        {
            context.Context.Response.Headers.XContentTypeOptions = "nosniff";
            if (path == "/fonts/abeezee-regular.ttf") context.Context.Response.ContentType = "font/ttf";
        }
    }
});
app.MapRazorPages();
app.Run();

public partial class Program { }
