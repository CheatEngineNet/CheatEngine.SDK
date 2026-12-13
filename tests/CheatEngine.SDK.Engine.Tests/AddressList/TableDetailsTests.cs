using CheatEngine.SDK.Engine.AddressList;
using CheatEngine.SDK.Engine.Inspection;
using CheatEngine.SDK.Engine.Tables;

using EngineAddressList = CheatEngine.SDK.Engine.AddressList.AddressList;

namespace CheatEngine.SDK.Engine.Tests.AddressList;

[Trait("Category", "NativeLua")]
public sealed class TableDetailsTests
{
	[Fact]
	public void DetailedLookupDistinguishesMissingInvalidAndFailedResults()
	{
		using AddressListTestHost host = new();
		MemoryRecord first = new(host.AddRecord(1));
		Assert.True(AddressListAccess.TryGetCurrent(out EngineAddressList list));
		Assert.Equal(InspectionStatus.Success, list.TryReadMemoryRecordById(new MemoryRecordId(1), out MemoryRecord found));
		Assert.Equal(first, found);
		Assert.Equal(InspectionStatus.NotFound, list.TryReadMemoryRecordById(new MemoryRecordId(2), out _));
		host.Execute("records[2] = records[1]");
		Assert.Equal(InspectionStatus.InvalidResult, list.TryReadMemoryRecordById(new MemoryRecordId(2), out _));
		host.Execute("list.getMemoryRecordByID = function() error('lookup failed') end");
		Assert.Equal(InspectionStatus.LuaFailure, list.TryReadMemoryRecordById(new MemoryRecordId(1), out _));
		Assert.Equal(0, host.State.Top);
	}

	[Theory]
	[InlineData("o.getters.ID = function() error('unreadable') end", InspectionStatus.LuaFailure)]
	[InlineData("o.props.ID = nil", InspectionStatus.InvalidResult)]
	[InlineData("o.props.ID = false", InspectionStatus.InvalidResult)]
	public void DetailedLookupDistinguishesFailedIdGetterFromInvalidId(string fields, InspectionStatus expected)
	{
		using AddressListTestHost host = new();
		host.AddRecord(1, extra: fields);
		Assert.True(AddressListAccess.TryGetCurrent(out EngineAddressList list));
		Assert.Equal(expected, list.TryReadMemoryRecordById(new MemoryRecordId(1), out MemoryRecord record));
		Assert.True(record.IsNull);
		Assert.Equal(0, host.State.Top);
	}

	[Theory]
	[InlineData("0", true, 0)]
	[InlineData("3", true, 3)]
	[InlineData("-1", false, 0)]
	[InlineData("nil", false, 0)]
	[InlineData("false", false, 0)]
	public void CountsAndVersionsRejectInvalidIntegers(string luaValue, bool expected, int number)
	{
		using AddressListTestHost host = new();
		MemoryRecord record = new(host.AddRecord(1, extra: "o.props.Count = " + luaValue));
		host.Execute("list.LoadedTableVersion = " + luaValue);
		Assert.True(AddressListAccess.TryGetCurrent(out EngineAddressList list));
		Assert.Equal(expected, list.TryGetLoadedTableVersion(out int version));
		Assert.Equal(number, version);
		Assert.Equal(expected, record.TryGetChildCount(out int count));
		Assert.Equal(number, count);
		Assert.Equal(0, host.State.Top);
	}

	[Theory]
	[InlineData("o.props.Type = 2; o.getters.Script = function() error('not applicable') end", 0,
		InspectionStatus.Success, null)]
	[InlineData("o.props.Type = 11; o.props.Script = ''", 0, InspectionStatus.Success, "")]
	[InlineData("o.props.Type = 11; o.props.Script = 'λ'", 2, InspectionStatus.Success, "λ")]
	[InlineData("o.props.Type = 11; o.props.Script = 'λ'", 1, InspectionStatus.DestinationTooSmall, null)]
	[InlineData("o.props.Type = 11; o.props.Script = 4", 1, InspectionStatus.InvalidResult, null)]
	[InlineData("o.props.Type = 11", 1, InspectionStatus.InvalidResult, null)]
	[InlineData("o.props.Type = 11; o.getters.Script = function() error('read') end", 1, InspectionStatus.LuaFailure, null)]
	[InlineData("o.getters.Type = function() error('type') end", 1, InspectionStatus.LuaFailure, null)]
	public void ScriptsPreserveAbsenceEmptyTextAndFailure(string fields, int limit, InspectionStatus expected,
		string? text)
	{
		using AddressListTestHost host = new();
		MemoryRecord record = new(host.AddRecord(1, extra: fields));
		Assert.Equal(expected, record.TryReadScript(limit, out string? result));
		Assert.Equal(text, result);
		Assert.Equal(0, host.State.Top);
	}

	[Theory]
	[InlineData("o.getters.OffsetCount = function() error('unreadable') end", InspectionStatus.LuaFailure)]
	[InlineData("o.props.OffsetCount = nil", InspectionStatus.InvalidResult)]
	[InlineData("o.props.OffsetCount = false", InspectionStatus.InvalidResult)]
	[InlineData("o.props.OffsetCount = -1", InspectionStatus.InvalidResult)]
	public void OffsetsDistinguishFailedCountGetterFromInvalidCount(string fields, InspectionStatus expected)
	{
		using AddressListTestHost host = new();
		MemoryRecord record = new(host.AddRecord(1, extra: fields));
		Assert.Equal(expected, record.TryReadOffset(0, out MemoryRecordOffset offset));
		Assert.Equal(default, offset);
		Assert.Equal(0, host.State.Top);
	}

	[Fact]
	public void OffsetsAreZeroBasedAndBothFieldsAreRequired()
	{
		using AddressListTestHost host = new();
		MemoryRecord record = new(host.AddRecord(1, extra: """
			o.props.OffsetCount = 3
			o.props.Offset = { [0] = -16, [1] = 2, [2] = 8 }
			o.props.OffsetText = { [0] = 'symbol-20', [1] = false, [2] = string.rep('x', 4097) }
			"""));
		Assert.Equal(InspectionStatus.Success, record.TryReadOffset(0, out MemoryRecordOffset offset));
		Assert.Equal(new MemoryRecordOffset(-16, "symbol-20"), offset);
		Assert.Equal(InspectionStatus.InvalidResult, record.TryReadOffset(1, out MemoryRecordOffset broken));
		Assert.Equal(default, broken);
		Assert.Equal(InspectionStatus.DestinationTooSmall, record.TryReadOffset(2, out _));
		Assert.Equal(InspectionStatus.NotFound, record.TryReadOffset(3, out _));
		Assert.Throws<ArgumentOutOfRangeException>(() => record.TryReadOffset(-1, out _));
		Assert.Equal(0, host.State.Top);
	}

	[Theory]
	[InlineData("false", "false", MemoryRecordGrouping.Record)]
	[InlineData("true", "false", MemoryRecordGrouping.Group)]
	[InlineData("true", "true", MemoryRecordGrouping.AddressGroup)]
	[InlineData("false", "true", MemoryRecordGrouping.AddressGroup)]
	public void GroupTypeDoesNotDependOnChildCount(string plain, string addressed, MemoryRecordGrouping expected)
	{
		using AddressListTestHost host = new();
		MemoryRecord record = new(host.AddRecord(1, extra:
			"o.props.IsGroupHeader = " + plain + "; o.props.IsAddressGroupHeader = " + addressed));
		Assert.True(record.TryGetGroupKind(out MemoryRecordGrouping kind));
		Assert.Equal(expected, kind);
		Assert.Equal(0, host.State.Top);
	}

	[Fact]
	public void RuntimeStatusNeverForcesAValueReadAndDistinguishesUnknownFromFalse()
	{
		using AddressListTestHost host = new();
		host.Execute("reads = 0");
		MemoryRecord record = new(host.AddRecord(1, extra: """
			o.getters.Value = function() reads = reads + 1; error('unexpected read') end
			o.props.AsyncProcessingTime = -1
			"""));
		Assert.Equal(InspectionStatus.Success, record.TryReadDiagnostics(out MemoryRecordDiagnostics idle));
		Assert.Null(idle.CachedReadability);
		Assert.Null(idle.ProcessingMilliseconds);
		host.Execute("records[1].IsReadable = false; records[1].AsyncProcessing = true");
		Assert.Equal(InspectionStatus.InvalidResult, record.TryReadDiagnostics(out _));
		host.Execute("records[1].AsyncProcessingTime = 27");
		Assert.Equal(InspectionStatus.Success, record.TryReadDiagnostics(out MemoryRecordDiagnostics running));
		Assert.Equal(new MemoryRecordDiagnostics(false, 27), running);
		Assert.Equal(0, host.ReadInteger("reads"));
		Assert.Equal(0, host.State.Top);
	}

	[Fact]
	public void AttachmentsCopyOnlyMetadataAndMapFailures()
	{
		using AddressListTestHost host = new();
		host.Execute("""
			function findTableFile(name)
			    if name == 'absent' then return nil end
			    if name == 'broken' then error('lookup error') end
			    if name == 'malformed' then return {Name = name, DoNotSave = 0} end
			    return setmetatable({Name = name, DoNotSave = true}, {
			        __index = function() error('unexpected field') end
			    })
			end
			""");
		const string Name = "résumé 'λ'.txt";
		Assert.Equal(InspectionStatus.Success, CheatTableFiles.TryFindAttachment(Name, out TableAttachmentInfo data));
		Assert.Equal(new TableAttachmentInfo(Name, true), data);
		Assert.Equal(InspectionStatus.NotFound, CheatTableFiles.TryFindAttachment("absent", out _));
		Assert.Equal(InspectionStatus.LuaFailure, CheatTableFiles.TryFindAttachment("broken", out _));
		Assert.Equal(InspectionStatus.InvalidResult, CheatTableFiles.TryFindAttachment("malformed", out _));
		Assert.Equal(0, host.State.Top);
	}
}
