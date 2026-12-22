using CK.Core;
using CK.TypeScript;
using CK.TS.Angular;

namespace CK.Ng.UserProfile.UserPassword;

[NgPackage]
[Requires<UserProfilePackage>]
[TypeScriptFile( "password-rules.ts", "PASSWORD_MIN_LENGTH", "PASSWORD_CRITERIA", "PasswordCriterion", "passwordComplexity", "passwordsMatch" )]
public class UserProfilePasswordPackage : TypeScriptPackage
{
}
