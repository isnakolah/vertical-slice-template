------------------------------ MODULE LastAdmin ------------------------------
(***************************************************************************)
(* The last-admin rule of DELETE /api/v1/organizations/{id}/members/{id}   *)
(* (docs/issues/organizations-remove-member.md): an organization always    *)
(* keeps at least one active admin, also when removals race.              *)
(*                                                                         *)
(* It models one organization's active admin memberships and removal      *)
(* requests sent at the same time. Each request is the handler's steps:   *)
(* begin, read the membership and the other admins, then save the soft    *)
(* delete. TLC tries every order of those steps. Members who aren't       *)
(* admins are left out: removing one never touches the rule.              *)
(***************************************************************************)

CONSTANTS
    Admins,     \* the organization's active admin memberships, e.g. {a1, a2}
    Requests,   \* removal requests sent at the same time, e.g. {r1, r2}
    Strategy,   \* how the handler guards the rule, see Begin
    NoOne       \* neither a request nor a membership

ASSUME Strategy \in {"ReadThenDelete", "LockOrganization"}
ASSUME NoOne \notin Admins \cup Requests

VARIABLES
    active,     \* admin memberships not removed: what the database holds
    pc,         \* each request's next step
    target,     \* the membership each request removes
    answer,     \* each request's status code, once it has one
    lockHolder  \* the request holding the organization's row lock, or NoOne

vars == <<active, pc, target, answer, lockHolder>>

TypeOK ==
    /\ active \subseteq Admins
    /\ pc \in [Requests -> {"idle", "begun", "checked", "done"}]
    /\ target \in [Requests -> Admins \cup {NoOne}]
    /\ answer \in [Requests -> {"none", "204", "404", "409"}]
    /\ lockHolder \in Requests \cup {NoOne}

Init ==
    /\ active = Admins
    /\ pc = [r \in Requests |-> "idle"]
    /\ target = [r \in Requests |-> NoOne]
    /\ answer = [r \in Requests |-> "none"]
    /\ lockHolder = NoOne

(* Request r arrives to remove membership m and opens its transaction.     *)
(* With LockOrganization it first locks the organization's row (SELECT ... *)
(* FOR UPDATE, or UPDLOCK on SQL Server), waiting while another request    *)
(* holds it.                                                               *)
Begin(r, m) ==
    /\ pc[r] = "idle"
    /\ Strategy = "LockOrganization" => lockHolder = NoOne
    /\ lockHolder' = IF Strategy = "LockOrganization" THEN r ELSE lockHolder
    /\ target' = [target EXCEPT ![r] = m]
    /\ pc' = [pc EXCEPT ![r] = "begun"]
    /\ UNCHANGED <<active, answer>>

(* Request r answers with code; its transaction, and its lock, end.        *)
Answer(r, code) ==
    /\ pc' = [pc EXCEPT ![r] = "done"]
    /\ answer' = [answer EXCEPT ![r] = code]
    /\ lockHolder' = IF lockHolder = r THEN NoOne ELSE lockHolder

(* The handler reads the membership and the other active admins.           *)
Check(r) ==
    /\ pc[r] = "begun"
    /\ UNCHANGED target
    /\ IF target[r] \notin active THEN
            Answer(r, "404") /\ UNCHANGED active
       ELSE IF active \ {target[r]} = {} THEN
            Answer(r, "409") /\ UNCHANGED active
       ELSE
            /\ pc' = [pc EXCEPT ![r] = "checked"]
            /\ UNCHANGED <<active, answer, lockHolder>>

(* SaveChanges writes the soft delete the handler decided on in Check,     *)
(* without reading again.                                                  *)
Delete(r) ==
    /\ pc[r] = "checked"
    /\ active' = active \ {target[r]}
    /\ Answer(r, "204")
    /\ UNCHANGED target

(* Every request has answered; nothing more happens.                       *)
Finished ==
    /\ \A r \in Requests : pc[r] = "done"
    /\ UNCHANGED vars

Next ==
    \/ \E r \in Requests, m \in Admins : Begin(r, m)
    \/ \E r \in Requests : Check(r) \/ Delete(r)
    \/ Finished

(* Every request is eventually sent, and a request that has begun keeps    *)
(* going. Strong fairness on Begin: under the lock it is enabled only now  *)
(* and then, whenever no one holds the lock.                               *)
Spec ==
    /\ Init
    /\ [][Next]_vars
    /\ \A r \in Requests :
        /\ SF_vars(\E m \in Admins : Begin(r, m))
        /\ WF_vars(Check(r))
        /\ WF_vars(Delete(r))

-----------------------------------------------------------------------------
(* What must hold.                                                         *)

(* The rule: the organization always keeps an active admin.                *)
AlwaysAnAdmin == active # {}

(* A membership is gone exactly when some request answered 204 for it.     *)
RemovedExactlyWhenAnswered204 ==
    \A m \in Admins :
        m \notin active <=> \E r \in Requests : answer[r] = "204" /\ target[r] = m

(* Every request gets an answer: no lock is held for ever.                 *)
EveryRequestAnswers == \A r \in Requests : <>(pc[r] = "done")

=============================================================================
