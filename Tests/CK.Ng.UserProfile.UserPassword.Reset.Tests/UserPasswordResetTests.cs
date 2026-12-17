using CK.AppIdentity;
using CK.Core;
using CK.Cris;
using CK.Cris.AspNet;
using CK.DB.User.UserPassword;
using CK.IO.Actor;
using CK.Ng.UserProfile.UserPassword.Reset.Tests.MyLayout;
using CK.SqlServer;
using CK.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using System.Diagnostics;
using static CK.Testing.MonitorTestHelper;
using Microsoft.Extensions.Configuration;
using System.Text.Json.Nodes;

namespace CK.Ng.UserProfile.UserPassword.Reset.Tests;

[TestFixture]
public class UserPasswordResetTests
{
    [TestCase( "test" )]
    [TestCase( "ck-watch", Explicit = true )]
    public async Task CK_Ng_UserProfile_UserPassword_Reset_Async( string yarnCommand )
    {
        var targetProjectPath = TestHelper.GetTypeScriptInlineTargetProjectPath();

        var configuration = TestHelper.CreateDefaultEngineConfiguration();
        configuration.FirstBinPath.Path = TestHelper.BinFolder;
        configuration.EnsureSqlServerConfigurationAspect();

        // The application is its own AuthCenter (with its HTTP front).
        configuration.FirstBinPath.AddAuthCenterApplication();
        configuration.FirstBinPath.Assemblies.AddRange( [ "CK.Ng.Cris.AspNet.Authentication.Basic",
                                                          "CK.DB.User.UserPassword.Reset",
                                                          "CK.Ng.UserProfile",
                                                          "CK.Ng.UserProfile.UserPassword",
                                                          "CK.Ng.UserProfile.UserPassword.Reset" ] );

        // Registering the Reset extension of IUserProfile is what puts isTemporaryPassword on the
        // generated TypeScript UserProfile, which the navigation guard reads.
        var tsConfig = configuration.FirstBinPath.EnsureTypeScriptConfigurationAspect( targetProjectPath,
                                                                                       typeof( IUpdateUserCommand ),
                                                                                       typeof( ISetUserNameCommand ),
                                                                                       typeof( IGetUserProfileQCommand ),
                                                                                       typeof( IO.User.UserPassword.Reset.ISetPasswordCommand ),
                                                                                       typeof( IO.User.UserPassword.Reset.IUserProfile ) ).EnsureCrisFrontier();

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
            // The TypeScript test drives the temporary flag itself, but a previous run may have left
            // it set: start from a known state.
            userTable.Database.ExecuteNonQuery( "update CK.tUserPassword set IsTemporary = 0 where UserId = @0", userId );
        }
        #endregion

        var map = engineRes.LoadMap();
        // ISetPasswordCommand requires the Critical level: a Basic login reaches it for 5 minutes (the default Critical
        // lifetime of the AuthCenter).
        await using var server = await map.CreateRunningAuthCenterApplicationAsync();
        await using var runner = TestHelper.CreateTypeScriptRunner( targetProjectPath, server.ServerAddress );
        await TestHelper.SuspendAsync( resume => resume );

        if( !Debugger.IsAttached && yarnCommand == "ck-watch" )
        {
            TestHelper.Monitor.Warn( $"No debugger currently attached. Changing ck-watch to test." );
            yarnCommand = "test";
        }
        runner.Run( yarnCommand );
    }
}
