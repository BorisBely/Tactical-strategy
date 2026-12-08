public static class SquadValidationText
{
	public static string First(
		SquadValidationResult _validation,
		SquadValidationSeverity _severity = SquadValidationSeverity.Error)
	{
		if (_validation == null)
			return "Операция отклонена";

		for (int i = 0; i < _validation.Issues.Count; i++)
		{
			if (_validation.Issues[i].Severity == _severity)
				return Describe(_validation.Issues[i]);
		}

		return "Операция отклонена";
	}

	public static string Describe(SquadValidationIssue _issue)
	{
		switch (_issue.Code)
		{
			case SquadValidationCode.EmptyDraft:
				return "Пустой черновик отряда";

			case SquadValidationCode.EmptySubgroup:
				return "Пустая подгруппа";

			case SquadValidationCode.DuplicateDisplayNumber:
				return "Номер отряда уже занят";

			case SquadValidationCode.SubgroupUnitCapacityExceeded:
				return $"В подгруппе будет {_issue.ActualValue} из {_issue.LimitValue}";

			case SquadValidationCode.SubgroupLimitExceeded:
				return $"Лимит подгрупп/бойцов: {_issue.ActualValue} из {_issue.LimitValue}";

			case SquadValidationCode.SquadUnitLimitExceeded:
				return $"В отряде будет {_issue.ActualValue} из {_issue.LimitValue}";

			case SquadValidationCode.SquadLimitExceeded:
				return $"Лимит отрядов: {_issue.ActualValue} из {_issue.LimitValue}";

			case SquadValidationCode.UnitInMultiplePlaces:
				return "Боец уже находится в другом отряде";

			case SquadValidationCode.VehicleAssignedToMultipleSquads:
				return "Машина уже закреплена за другим отрядом";

			case SquadValidationCode.DeploymentRequiresVehicle:
				return "Для этого развёртывания нужна машина";

			case SquadValidationCode.MissingDeploymentPoint:
				return "Не назначена точка развёртывания";

			case SquadValidationCode.NotEnoughVehicleSeats:
				return $"Мест {_issue.LimitValue}, бойцов {_issue.ActualValue}";

			case SquadValidationCode.EmbarkedCapacityExceeded:
				return $"В машине {_issue.LimitValue} мест на {_issue.ActualValue} бойцов";

			case SquadValidationCode.InvalidRequest:
				return "Некорректная операция";

			case SquadValidationCode.UnitIsInVehicle:
				return "Сначала высадите бойца";

			case SquadValidationCode.UnitUnavailable:
				return "Боец недоступен";

			case SquadValidationCode.TargetSquadMissing:
				return "Целевой отряд не найден";

			case SquadValidationCode.TargetSubgroupMissing:
				return "Целевая подгруппа не найдена";

			case SquadValidationCode.SourceSquadMissing:
				return "Исходный отряд не найден";

			case SquadValidationCode.BattleSquadCreationDisabled:
				return "Создание отрядов в бою запрещено";

			case SquadValidationCode.BattleReorganizationDisabled:
				return "Реорганизация в бою запрещена";

			case SquadValidationCode.VehicleReassignmentBlocked:
				return "Сначала освободите машину";

			case SquadValidationCode.VehicleAssignedToSquad:
				return "Сначала открепите машину от отряда";

			case SquadValidationCode.UnitNotInSquad:
				return "Боец может быть на миссии только в отряде";

			case SquadValidationCode.VehicleNotAssignedToSquad:
				return "Машина может быть на миссии только в отряде";

			case SquadValidationCode.MissionInvariantViolation:
				return "Нарушен состав миссии";

			case SquadValidationCode.TransportHostMissing:
				return "Отряд-хозяин не найден";

			case SquadValidationCode.TransportGuestMissing:
				return "Отряд-гость не найден";

			case SquadValidationCode.TransportHostHasNoVehicle:
				return "У отряда-хозяина нет машины";

			case SquadValidationCode.TransportGuestHasVehicle:
				return "У гостя есть своя машина";

			case SquadValidationCode.TransportGuestAlreadyTransported:
				return "Гость уже находится в транспорте";

			case SquadValidationCode.TransportHostAlreadyHasPassenger:
				return "В транспорте уже есть отряд";

			case SquadValidationCode.TransportCycle:
				return "Нельзя вложить отряд в самого себя";

			case SquadValidationCode.TransportCapacityExceeded:
				return $"В машине {_issue.LimitValue} мест, нужно {_issue.ActualValue}";

			case SquadValidationCode.TransportSeatOccupied:
				return "Место уже занято";

			case SquadValidationCode.TransportSeatUnitNotInTransport:
				return "Боец не из отряда-хозяина или гостя";

			case SquadValidationCode.TransportHostDisbandBlocked:
				return "Сначала открепите гостя от транспорта";

			case SquadValidationCode.TransportGuestDisbandBlocked:
				return "Сначала высадите отряд из транспорта";

			case SquadValidationCode.VehicleSeatInvalid:
				return "Некорректная рассадка";

			case SquadValidationCode.UndoUnavailable:
				return "Нечего отменять";

			case SquadValidationCode.RedoUnavailable:
				return "Нечего повторять";

			default:
				return _issue.Code.ToString();
		}
	}
}
