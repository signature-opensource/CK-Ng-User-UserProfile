using CK.AppIdentity;
using CK.Core;
using CK.Cris;
using CK.DB.User.UserPassword;
using CK.IO.Actor;
using CK.DB.User.UserPasskey;
using System.Security.Cryptography;
using CK.Ng.UserProfile.UserPasskey.Tests.MyLayout;
using CK.SqlServer;
using CK.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using static CK.Testing.MonitorTestHelper;
using Microsoft.Extensions.Configuration;
using System.Text.Json.Nodes;

namespace CK.Ng.UserProfile.UserPasskey.Tests;

[TestFixture]
public class UserPasskeyTests
{
    [Test]
    public async Task CK_Ng_UserProfile_UserPasskey_Async()
    {
        var targetProjectPath = TestHelper.GetTypeScriptInlineTargetProjectPath();

        var configuration = TestHelper.CreateDefaultEngineConfiguration();
        configuration.FirstBinPath.Path = TestHelper.BinFolder;
        configuration.EnsureSqlServerConfigurationAspect();

        // The application is its own AuthCenter (with its HTTP front).
        configuration.FirstBinPath.AddAuthCenterApplication();
        configuration.FirstBinPath.Assemblies.AddRange( [ "CK.DB.User.UserPassword",
                                                          "CK.Ng.Cris.AspNet.Authentication.Basic",
                                                          // The passkey scheme family and its provider.
                                                          "CK.AppIdentity.AuthCenter.Passkey",
                                                          "CK.DB.User.UserPasskey",
                                                          "CK.Ng.UserProfile",
                                                          "CK.Ng.UserProfile.UserPasskey" ] );
        configuration.FirstBinPath.Types.Add( typeof( MyLayoutPackage ) );

        var tsConfig = configuration.FirstBinPath.EnsureTypeScriptConfigurationAspect( targetProjectPath,
                                                                                       typeof( IGetUserProfileQCommand ),
                                                                                       typeof( IUserProfile ) ).EnsureCrisFrontier();
        tsConfig["ActiveCultures"] = new JsonArray( "fr" );

        var engineRes = await configuration.RunSuccessfullyAsync();

        // The "AppIdentity" configurable singleton is read by the generated code from the configuration of the startup
        // services. The application is its own AuthCenter.
        var identity = new MutableConfigurationSection( "AppIdentity" );
        AuthCenterApplicationTestingExtensions.DefaultIdentity( identity );
        var startup = new SimpleServiceContainer();
        startup.Add( typeof( IConfiguration ), new ConfigurationBuilder().AddInMemoryCollection( identity.AsEnumerable() ).Build() );
        var autoServices = engineRes.LoadMap().CreateAutomaticServices( startupServices: startup, configureServices: services => services.AddDataProtection() );
        using( var scope = autoServices.Services.CreateScope() )
        using( var ctx = new SqlStandardCallContext() )
        {
            var services = scope.ServiceProvider;
            var userTable = services.GetRequiredService<DB.Actor.UserTable>();
            var pwdTable = services.GetRequiredService<UserPasswordTable>();
            // TestUser has a password: what is seeded below is never its last sign-in method.
            var userId = userTable.Database.ExecuteScalar<int?>( "select UserId from CK.tUser where UserName = @0", "TestUser" ).GetValueOrDefault();
            if( userId <= 0 ) userId = await userTable.CreateUserAsync( ctx, 1, "TestUser" );
            await pwdTable.CreateOrUpdatePasswordUserAsync( ctx, 1, userId, "success", DB.Auth.UCLMode.CreateOrUpdate );
            // One passkey (the store doesn't verify the COSE key: random bytes are fine).
            userTable.Database.ExecuteNonQuery( "delete CK.tUserPasskey where UserId = @0", userId );
            var store = services.GetRequiredService<IPasskeyStore>();
            var handle = await store.GetOrCreateUserHandleAsync( TestHelper.Monitor, userId );
            await store.CreateAsync( TestHelper.Monitor, new PasskeyCredential( RandomNumberGenerator.GetBytes( 64 ),
                                                                                         userId,
                                                                                         handle,
                                                                                         RandomNumberGenerator.GetBytes( 77 ),
                                                                                         0,
                                                                                         backupEligible: true,
                                                                                         backupState: false,
                                                                                         Guid.NewGuid(),
                                                                                         ["internal"],
                                                                                         "Seeded key" ) );
        }

        var map = engineRes.LoadMap();
        // The Basic logins reach the Critical level: the section's Critical operations are tested.
        await using var server = await map.CreateRunningAuthCenterApplicationAsync( c =>
        {
            AuthCenterApplicationTestingExtensions.DefaultIdentity( c );
            // Its section declares the AuthCenter (DefaultIdentity declares its "Password" and "Weak" options).
            c["Local:AuthCenter:CriticalLifetimes:Basic"] = "00:05:00";
            c["Local:AuthCenter:Passkey:RpId"] = "localhost";
            c["Local:AuthCenter:Passkey:RpName"] = "Test";
            // The passkey origins are the ones of the parties: here, the application is its own front.
            c["Local:PublicUrl"] = "http://localhost";
        } );
        await using var runner = TestHelper.CreateTypeScriptRunner( targetProjectPath, server.ServerAddress );
        await TestHelper.SuspendAsync( resume => resume );
        runner.Run();
    }
}
