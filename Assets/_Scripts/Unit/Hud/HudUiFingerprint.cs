using UnityEngine;

/// <summary>ARCH.2.12.6: last-applied HUD widget state for write suppression.</summary>
public struct HudUiFingerprint
{
	public bool RootActive;
	public float AimFill;
	public float AmmoFill;
	public int AimColorHash;
	public int AmmoColorHash;
	public string Header;
	public string Footer;
	public int TeamColorHash;

	public bool MatchesContent(
		float _aimFill,
		float _ammoFill,
		int _aimColorHash,
		int _ammoColorHash,
		string _header,
		string _footer,
		int _teamColorHash)
	{
		return Mathf.Approximately(AimFill, _aimFill) &&
		       Mathf.Approximately(AmmoFill, _ammoFill) &&
		       AimColorHash == _aimColorHash &&
		       AmmoColorHash == _ammoColorHash &&
		       Header == _header &&
		       Footer == _footer &&
		       TeamColorHash == _teamColorHash;
	}

	public void Record(
		float _aimFill,
		float _ammoFill,
		int _aimColorHash,
		int _ammoColorHash,
		string _header,
		string _footer,
		int _teamColorHash)
	{
		AimFill = _aimFill;
		AmmoFill = _ammoFill;
		AimColorHash = _aimColorHash;
		AmmoColorHash = _ammoColorHash;
		Header = _header;
		Footer = _footer;
		TeamColorHash = _teamColorHash;
	}
}
