import json
import pytest
from exporters import format_numbers


def test_txt_json_csv_formats():
    assert format_numbers([2, 4, 6], "txt") == "2\n4\n6"
    assert json.loads(format_numbers([2, 4], "json")) == [2, 4]
    assert format_numbers([2, 4], "csv") == "value\r\n2\r\n4"


def test_invalid_format_and_values_rejected():
    with pytest.raises(ValueError):
        format_numbers([1], "xml")
    with pytest.raises(TypeError):
        format_numbers([1, True])
