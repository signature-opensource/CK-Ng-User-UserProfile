using CK.AppIdentity;
using CK.Core;
using CK.Cris;
using CK.Cris.AspNet;
using CK.DB.User.UserPassword;
using CK.IO.Actor;
using CK.IO.User.UserPassword;
using CK.Ng.UserProfile.UserPassword.Tests.MyLayout;
using CK.SqlServer;
using CK.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using static CK.Testing.MonitorTestHelper;
using Microsoft.Extensions.Configuration;
using System.Text.Json.Nodes;

namespace CK.Ng.UserProfile.UserPassword.Tests;

[TestFixture]
public class UserPasswordTests
{
    [Test]
    public async Task CK_Ng_UserProfile_UserPassword_Async()
    {
        var targetProjectPath = TestHelper.GetTypeScriptInlineTargetProjectPath();

        var configuration = TestHelper.CreateDefaultEngineConfiguration();
        configuration.FirstBinPath.Path = TestHelper.BinFolder;
        configuration.EnsureSqlServerConfigurationAspect();

        // The application is its own AuthCenter (with its HTTP front).
        configuration.FirstBinPath.AddAuthCenterApplication();
        configuration.FirstBinPath.Assemblies.Add( "CK.DB.User.UserPassword" );
        configuration.FirstBinPath.Assemblies.Add( "CK.Ng.Cris.AspNet.Authentication.Basic" );
        configuration.FirstBinPath.Assemblies.Add( "CK.Ng.UserProfile" );
        configuration.FirstBinPath.Assemblies.Add( "CK.Ng.UserProfile.UserPassword" );

        var tsConfig = configuration.FirstBinPath.EnsureTypeScriptConfigurationAspect( targetProjectPath,
                                                                                       typeof( IGetUserProfileQCommand ),
                                                                                       typeof( ISetPasswordCommand ),
                                                                                       typeof( ISetUserNameCommand ),
                                                                                       typeof( ISetUserNameCommandResult ),
                                                                                       typeof( IUpdateUserCommand ),
                                                                                       typeof( IUpdateUserCommandResult ),
                                                                                       typeof( IUserProfile ) ).EnsureCrisFrontier();

        tsConfig["ActiveCultures"] = new JsonArray( "fr" );
        var engineRes = (await configuration.RunSuccessfullyAsync());

        #region Ensuring TestUser and its password...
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
            var pocoDir = services.GetRequiredService<PocoDirectory>();
            var backgroundExecutor = services.GetRequiredService<CrisBackgroundExecutor>();
            var userTable = services.GetRequiredService<DB.Actor.UserTable>();
            var pwdTable = services.GetRequiredService<UserPasswordTable>();

            var userName = "TestUser";
            var resId = userTable.Database.ExecuteScalar<int?>( "select UserId from CK.tUser where UserName = @0",
                                                                userName );
            var userId = resId.GetValueOrDefault();
            if( userId <= 0 )
            {
                var cmd = pocoDir.Create<ICreateUserCommand>( c =>
                {
                    c.ActorId = 1;
                    c.UserName = userName;
                } );
                var executingCmd = backgroundExecutor.Submit( TestHelper.Monitor, cmd, incomingValidationCheck: false )
                                                     .WithResult<ICreateUserCommandResult>();
                var res = await executingCmd.Result;
                userId = res.UserIdResult;
            }

            await pwdTable.CreateOrUpdatePasswordUserAsync( ctx, 1, userId, "success", DB.Auth.UCLMode.CreateOrUpdate );
        }
        #endregion

        var map = engineRes.LoadMap();
        // The Basic logins don't reach the Critical level: the change password form asks for a recent login.
        await using var server = await map.CreateRunningAuthCenterApplicationAsync( c =>
        {
            AuthCenterApplicationTestingExtensions.DefaultIdentity( c );
            // Its section declares the AuthCenter (DefaultIdentity declares its "Password" and "Weak" options).
            c["Local:AuthCenter:CriticalLifetimes:Basic"] = "00:00:00";
        } );
        await using var runner = TestHelper.CreateTypeScriptRunner( targetProjectPath, server.ServerAddress );
        await TestHelper.SuspendAsync( resume => resume );
        runner.Run();
    }
}
