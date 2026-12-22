using CK.Core;
using CK.IO.Actor;
using CK.Ng.Cris.AspNet.Authentication;
using CK.Ng.Localization;
using CK.TS.Angular;
using CK.TypeScript;

namespace CK.Ng.UserProfile;

[TypeScriptPackage]
[Requires<LocalizationPackage, NgCrisAuthenticationPackage>]
[TypeScriptFile( "user-service.ts", "UserService" )]
[NgProviderImport( "UserService" )]
[NgProviderImport( "provideAppInitializer", From = "@angular/core" )]
[NgProvider( "provideAppInitializer( () => { inject( UserService ); } )" )]
[RegisterTypeScriptType<IUpdateUserCommand>]
[RegisterTypeScriptType<ISetUserNameCommand>]
[RegisterTypeScriptType<IGetUserProfileQCommand>]
public class UserProfilePackage : TypeScriptPackage
{
}
