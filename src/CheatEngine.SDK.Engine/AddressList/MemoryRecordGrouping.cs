namespace CheatEngine.SDK.Engine.AddressList;

/// <summary>Structural kind of an address-list entry, independent of how many children it has.</summary>
public enum MemoryRecordGrouping
{
	/// <summary>A regular entry, which can still contain children.</summary>
	Record,

	/// <summary>A group header with no address.</summary>
	Group,

	/// <summary>A group header with an address.</summary>
	AddressGroup
}
