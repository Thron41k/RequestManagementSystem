using Microsoft.EntityFrameworkCore;
using RequestManagement.Server.Data;
using RequestManagement.Server.Services;
using RequestManagement.Common.Interfaces;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Server.Kestrel.Core;

var builder = WebApplication.CreateBuilder(args);


//// Ðåãèñòðàöèÿ êîíòåêñòà ÁÄ
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

//builder.Services.AddDbContext<ApplicationDbContext>(options =>
//    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"))
//        .LogTo(Console.WriteLine, LogLevel.Information) // âûâîä âñåõ SQL â êîíñîëü
//        .EnableSensitiveDataLogging() // ïîêàæåò ðåàëüíûå ïàðàìåòðû
//        .EnableDetailedErrors());

// Ðåãèñòðàöèÿ ñåðâèñîâ
builder.Services.AddScoped<INomenclatureService, NomenclatureService>();
builder.Services.AddScoped<IStockService, StockService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IExpenseService, ExpenseService>();
builder.Services.AddScoped<IIncomingService, IncomingService>();
builder.Services.AddScoped<IWarehouseService, WarehouseService>();
builder.Services.AddScoped<ICommissionsService, CommissionsService>();
builder.Services.AddScoped<INomenclatureAnalogService, NomenclatureAnalogService>();
builder.Services.AddScoped<IEquipmentService, EquipmentService>();
builder.Services.AddScoped<IDriverService, DriverService>();
builder.Services.AddScoped<IDefectGroupService, DefectGroupService>();
builder.Services.AddScoped<IDefectService, DefectService>();
builder.Services.AddScoped<IEquipmentGroupService, EquipmentGroupService>();
builder.Services.AddScoped<ISparePartsOwnershipService, SparePartsOwnershipService>();
builder.Services.AddScoped<IMaterialsInUseService, MaterialsInUseService>();
builder.Services.AddScoped<IReasonsForWritingOffMaterialsFromOperationService, ReasonsForWritingOffMaterialsFromOperationService>();

var tlsCertificatePath = builder.Configuration["Tls:CertificatePath"];
var tlsCertificatePassword = builder.Configuration["Tls:CertificatePassword"];

var hasTlsCertificatePath = !string.IsNullOrWhiteSpace(tlsCertificatePath);
var hasTlsCertificatePassword = !string.IsNullOrWhiteSpace(tlsCertificatePassword);

if (hasTlsCertificatePath != hasTlsCertificatePassword)
{
    throw new InvalidOperationException(
        "Both TLS certificate path and password must be configured.");
}

builder.WebHost.ConfigureKestrel(options =>
{
    // Temporary HTTP endpoints for existing clients during migration.
    options.ListenAnyIP(5000, listenOptions =>
    {
        listenOptions.Protocols = HttpProtocols.Http2;
    });

    options.ListenAnyIP(5001, listenOptions =>
    {
        listenOptions.Protocols = HttpProtocols.Http1;
    });

    // Enable TLS endpoints when a certificate is configured.
    if (hasTlsCertificatePath)
    {
        // Native gRPC: HTTP/2 over TLS.
        options.ListenAnyIP(5443, listenOptions =>
        {
            listenOptions.Protocols = HttpProtocols.Http2;
            listenOptions.UseHttps(tlsCertificatePath!, tlsCertificatePassword!);
        });

        // gRPC-Web: HTTP/1.1 over TLS.
        options.ListenAnyIP(5444, listenOptions =>
        {
            listenOptions.Protocols = HttpProtocols.Http1;
            listenOptions.UseHttps(tlsCertificatePath!, tlsCertificatePassword!);
        });
    }
});

var key = Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"] ?? throw new InvalidOperationException());
builder.Services.AddAuthorization();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(key)
        };
    });

builder.Services.AddGrpc();

var app = builder.Build();
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

app.UseRouting();
app.UseGrpcWeb(new GrpcWebOptions { DefaultEnabled = true });

app.UseAuthentication();
app.UseAuthorization();

app.MapGrpcService<RequestManagement.Server.Controllers.NomenclatureController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.NomenclatureController>().RequireHost("*:5000", "*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.StockController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.StockController>().RequireHost("*:5000", "*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.AuthController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.AuthController>().RequireHost("*:5000", "*:5443");

app.MapGrpcService<RequestManagement.Server.Controllers.UserManagementController>()
    .EnableGrpcWeb().RequireHost("*:5001", "*:5444").RequireAuthorization();
app.MapGrpcService<RequestManagement.Server.Controllers.UserManagementController>()
    .RequireHost("*:5000", "*:5443").RequireAuthorization();
app.MapGrpcService<RequestManagement.Server.Controllers.ExpenseController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.ExpenseController>().RequireHost("*:5000", "*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.IncomingController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.IncomingController>().RequireHost("*:5000", "*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.WarehouseController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.WarehouseController>().RequireHost("*:5000", "*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.CommissionsController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.CommissionsController>().RequireHost("*:5000", "*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.NomenclatureAnalogController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.NomenclatureAnalogController>().RequireHost("*:5000", "*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.EquipmentController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.EquipmentController>().RequireHost("*:5000", "*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.DriverController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.DriverController>().RequireHost("*:5000", "*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.DefectController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.DefectController>().RequireHost("*:5000", "*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.DefectGroupController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.DefectGroupController>().RequireHost("*:5000", "*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.EquipmentGroupController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.EquipmentGroupController>().RequireHost("*:5000", "*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.SparePartsOwnershipController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.SparePartsOwnershipController>().RequireHost("*:5000", "*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.MaterialsInUseController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.MaterialsInUseController>().RequireHost("*:5000", "*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.ReasonsForWritingOffMaterialsFromOperationController>().EnableGrpcWeb().RequireHost("*:5001", "*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.ReasonsForWritingOffMaterialsFromOperationController>().RequireHost("*:5000", "*:5443");

app.Run();