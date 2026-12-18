using CK.Auth;
using CK.Cris;

namespace CK.IO.Actor;

public partial interface IUpdateUserCommand : ICommand<IUpdateUserCommandResult>, ICommandSimpleBatch, ICommandCurrentCulture, ICommandAuthNormal
{
}

public partial interface IUpdateUserCommandResult : ISimpleBatchCommandResultPart { }

public partial interface ITestBatchCommand : ICommand, ICommandSimpleBatch
{
    public IDictionary<string, IAbstractCommand> Test2 { get; }
    public IList<IAbstractCommand> Test3 { get; }
    public ICreateUserCommand Test4 { get; set; }
    public ITestCommand Test5 { get; set; }
}

public partial interface ITestCommand : ICommand, ICommandSimpleBatch { }
