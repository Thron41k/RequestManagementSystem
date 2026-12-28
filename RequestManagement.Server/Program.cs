using Microsoft.EntityFrameworkCore;
using RequestManagement.Server.Data;
using RequestManagement.Server.Services;
using RequestManagement.Common.Interfaces;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Server.Kestrel.Core;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<INomenclatureService, NomenclatureService>();
builder.Services.AddScoped<IStockService, StockService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IExpenseService, ExpenseService>();
builder.Services.AddScoped<IWarehouseTransferService, WarehouseTransferService>();
builder.Services.AddScoped<IExpenseDocumentService, ExpenseDocumentService>();
builder.Services.AddScoped<IIncomingService, IncomingService>();
builder.Services.AddScoped<WarehouseScanIssueUploadService>();
builder.Services.AddScoped<WarehouseScanTransferDeletionService>();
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

if (!hasTlsCertificatePath || !hasTlsCertificatePassword)
{
    throw new InvalidOperationException(
        "TLS certificate path and password must be configured. Plain HTTP endpoints are disabled.");
}

builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenAnyIP(5443, listenOptions =>
    {
        listenOptions.Protocols = HttpProtocols.Http2;
        listenOptions.UseHttps(tlsCertificatePath!, tlsCertificatePassword!);
    });

    options.ListenAnyIP(5444, listenOptions =>
    {
        listenOptions.Protocols = HttpProtocols.Http1;
        listenOptions.UseHttps(tlsCertificatePath!, tlsCertificatePassword!);
    });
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

// WarehouseScan downloads its catalog as one atomic snapshot. Raise the response
// limit for this endpoint while keeping the request limit intentionally small.
builder.Services.AddGrpc(options =>
{
    options.MaxReceiveMessageSize = 4 * 1024 * 1024;
    options.MaxSendMessageSize = 64 * 1024 * 1024;
});

var app = builder.Build();
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

app.UseRouting();
app.UseGrpcWeb(new GrpcWebOptions { DefaultEnabled = true });

app.UseAuthentication();
app.UseAuthorization();

app.MapGrpcService<RequestManagement.Server.Controllers.NomenclatureController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.NomenclatureController>().RequireHost("*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.StockController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.StockController>().RequireHost("*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.AuthController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.AuthController>().RequireHost("*:5443");

app.MapGrpcService<RequestManagement.Server.Controllers.UserManagementController>()
    .EnableGrpcWeb().RequireHost("*:5444").RequireAuthorization();
app.MapGrpcService<RequestManagement.Server.Controllers.UserManagementController>()
    .RequireHost("*:5443").RequireAuthorization();
app.MapGrpcService<RequestManagement.Server.Controllers.ExpenseController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.ExpenseController>().RequireHost("*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.IncomingController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.IncomingController>().RequireHost("*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.WarehouseController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.WarehouseController>().RequireHost("*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.CommissionsController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.CommissionsController>().RequireHost("*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.NomenclatureAnalogController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.NomenclatureAnalogController>().RequireHost("*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.EquipmentController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.EquipmentController>().RequireHost("*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.DriverController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.DriverController>().RequireHost("*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.DefectController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.DefectController>().RequireHost("*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.DefectGroupController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.DefectGroupController>().RequireHost("*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.EquipmentGroupController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.EquipmentGroupController>().RequireHost("*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.SparePartsOwnershipController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.SparePartsOwnershipController>().RequireHost("*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.MaterialsInUseController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.MaterialsInUseController>().RequireHost("*:5443");
app.MapGrpcService<RequestManagement.Server.Controllers.ReasonsForWritingOffMaterialsFromOperationController>().EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.ReasonsForWritingOffMaterialsFromOperationController>().RequireHost("*:5443");

// WarehouseScan sync endpoint is authenticated inside the controller and is
// available through both native gRPC and gRPC-Web.
app.MapGrpcService<RequestManagement.Server.Controllers.WarehouseScanSyncController>()
    .EnableGrpcWeb().RequireHost("*:5444");
app.MapGrpcService<RequestManagement.Server.Controllers.WarehouseScanSyncController>()
    .RequireHost("*:5443");

app.Run();
