using CK.AppIdentity;
using CK.Core;
using CK.Cris;
using CK.Cris.AspNet;
using CK.DB.Actor.ActorEMail;
using CK.DB.User.UserPassword;
using CK.IO.Actor;
using CK.IO.UserProfile.UserPassword.Lost;
using CK.Ng.UserProfile.UserPassword.Lost.Tests.MyLayout;
using CK.Setup;
using CK.SqlServer;
using CK.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Shouldly;
using System;
using System.Diagnostics;
using static CK.Testing.MonitorTestHelper;
using Microsoft.Extensions.Configuration;

namespace CK.Ng.UserProfile.UserPassword.Lost.Tests;

[TestFixture]
public class UserPasswordLostTests
{
    /// <summary>
    /// The address the TypeScript test uses: it must resolve to TestUser.
    /// </summary>
    const string TestUserEMail = "testuser@example.com";

    [TestCase( "test" )]
    [TestCase( "ck-watch", Explicit = true )]
    public async Task CK_Ng_UserProfile_UserPassword_Lost_Async( string yarnCommand )
    {
        var targetProjectPath = TestHelper.GetTypeScriptInlineTargetProjectPath();

        var configuration = TestHelper.CreateDefaultEngineConfiguration();
        configuration.FirstBinPath.Path = TestHelper.BinFolder;
        configuration.EnsureSqlServerConfigurationAspect();

        // The application is its own AuthCenter (with its HTTP front).
        configuration.FirstBinPath.AddAuthCenterApplication();
        configuration.FirstBinPath.Assemblies.AddRange( [ "CK.Ng.Cris.AspNet.Authentication.Basic",
                                                          "CK.DB.User.UserPassword",
                                                          // The e-mail to user resolution reads CK.tActorEMail and the
                                                          // FirstName/LastName that NamedUser adds to CK.vUser.
                                                          "CK.DB.Actor.ActorEMail",
                                                          "CK.DB.User.NamedUser",
                                                          // The "MailKit" option of the "MailSender" (the mails are written
                                                          // in a pickup directory).
                                                          "CK.Mailer.MailKit",
                                                          "CK.Ng.UserProfile",
                                                          "CK.Ng.UserProfile.UserPassword",
                                                          "CK.Ng.UserProfile.UserPassword.Lost",
                                                          // The server side (the handler, the token, the mails).
                                                          "CK.UserProfile.UserPassword.Lost" ] );

        var tsConfig = configuration.FirstBinPath.EnsureTypeScriptConfigurationAspect( targetProjectPath,
                                                                                       typeof( IGetUserProfileQCommand ),
                                                                                       typeof( ISendForgotPasswordEmailCommand ),
                                                                                       typeof( IRecoverPasswordCommand ),
                                                                                       typeof( IO.User.UserPassword.ISetPasswordCommand ),
                                                                                       typeof( IUserProfile ) );

        tsConfig.ActiveCultures.Add( NormalizedCultureInfo.EnsureNormalizedCultureInfo( "fr" ) );

        // Back-end translations: the "Globalization" singleton merges the Res/locales of the packages that carry a
        // [Globalization.LocalePackage] for the active cultures of the App, configured by its root key "Globalization" (the
        // configuration of the AppContext that the engine run receives). Without the translations the UserMessage
        // answers fall back to the English text written in the handler.
        var appContext = ImmutableConfigurationSection.CreateFromJson( "ckonf", """{ "App": { "Globalization": { "ActiveCultures": "fr" } } }""" );

        configuration.FirstBinPath.Types.Add( typeof( TestClientApplicationFeatureDriver ) );
        // A new generated assembly per run (as the RunSuccessfullyAsync of CK.Testing does).
        configuration.GeneratedAssemblyName = EngineConfiguration.GeneratedAssemblyNamePrefix + DateTime.UtcNow.ToString( ".yMMdHHmsfffff" );
        var engineRes = (await configuration.RunAsync( TestHelper.Monitor, appContextConfiguration: appContext )).ShouldNotBeNull();
        engineRes.Status.ShouldNotBe( RunStatus.Failed );

        // The mailer writes to a pickup directory instead of sending: the real PasswordLostMailer
        // runs, so the Fluid templates are actually rendered and can be asserted on.
        // Under obj/ so that the produced .eml files stay out of the way of git.
        var pickupDirectory = TestHelper.TestProjectFolder.AppendPart( "obj" ).AppendPart( "MailPickup" );
        if( Directory.Exists( pickupDirectory ) ) Directory.Delete( pickupDirectory, true );
        Directory.CreateDirectory( pickupDirectory );

        // PasswordLostTokenService, the front URL resolver and the mailer all read the "AppIdentity"
        // configuration: a real host gets it from appsettings, here it is built in memory.
        void Identity( MutableConfigurationSection c )
        {
            c["FullName"] = "Test/$UserPasswordLost";
            // The application is its own AuthCenter (its section declares it, with its opt-in options).
            c["Local:AuthCenter:Password"] = "true";
            c["Local:AuthCenter:Weak"] = "true";
            // The links of the mails target the default client application of the party (TestClientApplicationFeatureDriver).
            c["Local:PublicUrl"] = "https://front.example.com";
            // Exercises the configurable lifetime rather than the 2 hours default (the PasswordLost option of the AuthCenter).
            c["Local:AuthCenter:PasswordLost:TokenLifetime"] = "00:45:00";
            c["Local:MailSender:MailKit:Senders:Pickup:UsePickupDirectory"] = "true";
            c["Local:MailSender:MailKit:Senders:Pickup:PickupDirectory"] = pickupDirectory;
            c["Local:MailSender:MailKit:Senders:Pickup:SendEmail"] = "false";
            // The default sender is another one: the PasswordLost option names its sender (the mails are in the pickup directory).
            c["Local:MailSender:MailKit:Senders:NoReply:UsePickupDirectory"] = "true";
            c["Local:MailSender:MailKit:Senders:NoReply:PickupDirectory"] = TestHelper.TestProjectFolder.AppendPart( "obj" ).AppendPart( "MailNoReply" );
            c["Local:MailSender:MailKit:Senders:NoReply:SendEmail"] = "false";
            c["Local:MailSender:Default"] = "NoReply";
            c["Local:AuthCenter:PasswordLost:Sender"] = "Pickup";
        }
        // The "AppIdentity" configurable singleton is read by the generated code from the configuration of the startup
        // services.
        var identity = new MutableConfigurationSection( "AppIdentity" );
        Identity( identity );
        var startup = new SimpleServiceContainer();
        startup.Add( typeof( IConfiguration ), new ConfigurationBuilder().AddInMemoryCollection( identity.AsEnumerable() ).Build() );

        static void ConfigureHostServices( IServiceCollection services )
        {
            // The recovery token is protected by ASP.NET Core Data Protection.
            services.AddDataProtection();
        }

        #region Ensuring TestUser, its password and its validated primary e-mail...
        var autoServices = engineRes.LoadMap().CreateAutomaticServices( startupServices: startup, configureServices: ConfigureHostServices );
        using( var scope = autoServices.Services.CreateScope() )
        using( var ctx = new SqlStandardCallContext() )
        {
            var services = scope.ServiceProvider;
            var pocoDir = services.GetRequiredService<PocoDirectory>();
            var backgroundExecutor = services.GetRequiredService<CrisBackgroundExecutor>();
            var userTable = services.GetRequiredService<DB.Actor.UserTable>();
            var pwdTable = services.GetRequiredService<UserPasswordTable>();
            var emailTable = services.GetRequiredService<ActorEMailTable>();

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

            // Only a primary AND validated address is accepted by the flow.
            await emailTable.AddEMailAsync( ctx, 1, userId, TestUserEMail, isPrimary: true );
            await emailTable.ValidateEMailAsync( ctx, 1, userId, TestUserEMail );
        }
        #endregion

        var map = engineRes.LoadMap();
        await using var server = await map.CreateRunningAuthCenterApplicationAsync( Identity );
        await using var runner = TestHelper.CreateTypeScriptRunner( targetProjectPath, server.ServerAddress );
        await TestHelper.SuspendAsync( resume => resume );

        if( !Debugger.IsAttached && yarnCommand == "ck-watch" )
        {
            TestHelper.Monitor.Warn( $"No debugger currently attached. Changing ck-watch to test." );
            yarnCommand = "test";
        }
        runner.Run( yarnCommand );

        #region The TypeScript test asked for one recovery mail: it must have been rendered and dropped.
        var mails = Directory.GetFiles( pickupDirectory );
        mails.ShouldNotBeEmpty( "The known address must have produced exactly one mail." );
        var body = File.ReadAllText( mails[0] );
        // Written by PasswordLost.Body.*.liquid: proves the templates render and that the link
        // points to the renamed route. No "/#/" here: the CK Angular app uses provideRouter
        // without withHashLocation, so a hash link lands on the home page instead.
        body.ShouldContain( "https://front.example.com/auth/recover-password/" );
        body.ShouldNotContain( "/#/" );
        // The TypeScript test carries currentCultureName = "fr" on the command, so the mailer
        // picked the French templates: proves the culture reaches the rendering.
        body.ShouldContain( "valable pendant" );
        // {{ validityHours }} rendered from the configured 45 minutes, floored to one hour.
        body.ShouldContain( "1 heure(s)" );
        // The unknown address must not have produced anything.
        mails.Length.ShouldBe( 1 );
        #endregion
    }
}
