# Spec 08 — demo run evidence (2026-12-21)

`demo.sh` run on Windows 11 (Git Bash, jq 1.8.1, Docker 29.9.3, Compose v5.7.0), in a separate compose
project on host ports 15080, 15090 and 15432 so that the existing local database was left alone. Run 1 started
with an empty database and run 2 reused it (AC-01, AC-02). Image layers were already cached.

## Run 1 (255 s)

```
#   Scenario                          Requirement  Expected                     Actual                       Result
1   Approved                          REQ-17       Approved, authorised 1999    Approved, authorised 1999    PASS
2   Declined                          REQ-18       Declined, not retryable      Declined, not retryable      PASS
3   Same payment twice                REQ-19       202, 200, 409                202, 200, 409                PASS
4   Duplicate notifications           REQ-20       Approved, 1 inbox, 1 event   Approved, 1 inbox, 1 event   PASS
5   Notifications out of order        REQ-21       Approved; then Refunded      Approved; then Refunded      PASS
6   Reversal                          REQ-22       Reversed                     Reversed                     PASS
7   Refund                            REQ-23       PartiallyRefunded 1500       PartiallyRefunded 1500       PASS
8   Timeout                           REQ-24       Approved, 1 submission       Approved, 1 submission       PASS
9   Partial, response lost            DEC-15       null, then 13889             null, then 13889             PASS
10  Never charge late                 DEC-04       Failed, 0 sent               Failed, 0 sent               PASS
11  Daily summary for 2026-12-20      REQ-30       3 lines match                3 lines match                PASS
Summary: 11 passed, 0 failed
```

## Run 2 (229 s)

```
#   Scenario                          Requirement  Expected                     Actual                       Result
1   Approved                          REQ-17       Approved, authorised 1999    Approved, authorised 1999    PASS
2   Declined                          REQ-18       Declined, not retryable      Declined, not retryable      PASS
3   Same payment twice                REQ-19       202, 200, 409                202, 200, 409                PASS
4   Duplicate notifications           REQ-20       Approved, 1 inbox, 1 event   Approved, 1 inbox, 1 event   PASS
5   Notifications out of order        REQ-21       Approved; then Refunded      Approved; then Refunded      PASS
6   Reversal                          REQ-22       Reversed                     Reversed                     PASS
7   Refund                            REQ-23       PartiallyRefunded 1500       PartiallyRefunded 1500       PASS
8   Timeout                           REQ-24       Approved, 1 submission       Approved, 1 submission       PASS
9   Partial, response lost            DEC-15       null, then 13889             null, then 13889             PASS
10  Never charge late                 DEC-04       Failed, 0 sent               Failed, 0 sent               PASS
11  Daily summary for 2026-12-20      REQ-30       3 lines match                3 lines match                PASS
Summary: 11 passed, 0 failed
```

## Forced failure (AC-03)

A temporary copy expecting an authorised amount of 2000 in scenario 1, with scenarios 2 to 10 removed and a
10 s timeout. It exited `1`. The "Actual" column shows the true values, which the altered condition rejected.

```
#   Scenario                          Requirement  Expected                     Actual                       Result
1   Approved                          REQ-17       Approved, authorised 1999    Approved, authorised 1999    FAIL
11  Daily summary for 2026-12-20      REQ-30       3 lines match                3 lines match                PASS
Summary: 1 passed, 1 failed
```
